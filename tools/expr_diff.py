#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
expr_diff.py —— 算式数值等价测试（第 1 层）

思路：
  原版 GLSL（spirv-cross 的 SSA 形态）与端口 HLSL 都按"名字 = 表达式"解析出来，
  同喂一组数值输入（uv 网格 + 已知常量），两边各算一遍，逐点比标量/向量输出。
  差异定位到具体变量，而不是"整体不对"。

为什么这样能抓到 ringP 掉 +pivot 那类问题：
  原版 _348（光环权重）在 uv=(0.5,0.52) 附近应为 1（圆心处），
  端口少一项时同一点算出来是 0，差值 1.0，直接报 FAIL。

用法：
  python3 tools/expr_diff.py                 # 跑登记表里的全部映射
  python3 tools/expr_diff.py --selfcheck     # 用"修复前"的版本来验证工具确实能报错
  python3 tools/expr_diff.py --const         # 附带常量多重集审计
"""
import argparse
import math
import re
import sys

# ---------------------------------------------------------------- 表达式解析

TOKEN = re.compile(r"""
    (?P<num>[0-9]+(?:\.[0-9]*)?(?:[eE][+-]?[0-9]+)?[fF]?)
  | (?P<ident>[A-Za-z_][A-Za-z_0-9]*)
  | (?P<op>\|\||&&|==|!=|<=|>=|<<|>>|\+|-|\*|/|%|<|>|!|~|&|\||\^|\?)
  | (?P<punc>[()\[\],.:])
  | (?P<ws>\s+)
""", re.VERBOSE)


def tokenize(s):
    i, out = 0, []
    while i < len(s):
        m = TOKEN.match(s, i)
        if not m:
            raise ValueError("无法分词 @" + str(i) + ": " + s[i:i + 20])
        i = m.end()
        kind = m.lastgroup
        if kind == "ws":
            continue
        out.append((kind, m.group()))
    return out


def to_float(tok):
    t = tok.rstrip("fF")
    return float(t)


class Parser:
    """极简 C 风格表达式解析：三元 > || > && > 比较 > 加减 > 乘除 > 一元 > 后缀"""

    PREC = {"||": 1, "&&": 2, "==": 3, "!=": 3, "<": 4, "<=": 4, ">": 4, ">=": 4,
            "+": 5, "-": 5, "*": 6, "/": 6, "%": 6}

    def __init__(self, toks):
        self.t = toks
        self.i = 0

    def peek(self, k=0):
        j = self.i + k
        return self.t[j] if j < len(self.t) else (None, None)

    def eat(self, val=None):
        tok = self.peek()
        if val is not None and tok[1] != val:
            raise ValueError("期望 " + val + " 实得 " + str(tok))
        self.i += 1
        return tok

    def parse(self):
        node = self.ternary()
        if self.i != len(self.t):
            raise ValueError("多余记号: " + str(self.t[self.i:]))
        return node

    def ternary(self):
        cond = self.binary(1)
        if self.peek()[1] == "?":
            self.eat("?")
            a = self.ternary()
            self.eat(":")
            b = self.ternary()
            return ("?:", cond, a, b)
        return cond

    def binary(self, minprec):
        lhs = self.unary()
        while True:
            tok = self.peek()
            op = tok[1]
            prec = self.PREC.get(op)
            if prec is None or prec < minprec:
                return lhs
            self.eat()
            rhs = self.binary(prec + 1)
            lhs = ("bin", op, lhs, rhs)

    def unary(self):
        tok = self.peek()
        if tok[1] in ("-", "+", "!"):
            self.eat()
            return ("un", tok[1], self.unary())
        return self.postfix(self.primary())

    def primary(self):
        kind, val = self.peek()
        if kind == "num":
            self.eat()
            return ("num", to_float(val))
        if kind == "ident":
            self.eat()
            name = val
            # 成员访问 a.b 视为一个整体名字（如 cb0._m19 由 env 提供）
            while self.peek()[1] == "." and self.peek(1)[0] == "ident":
                self.eat(".")
                name += "." + self.eat()[1]
            if self.peek()[1] == "(":
                self.eat("(")
                args = []
                if self.peek()[1] != ")":
                    args.append(self.ternary())
                    while self.peek()[1] == ",":
                        self.eat(",")
                        args.append(self.ternary())
                self.eat(")")
                return ("call", name, args)
            return ("var", name)
        if val == "(":
            self.eat("(")
            node = self.ternary()
            self.eat(")")
            return node
        raise ValueError("无法解析的主项: " + str((kind, val)))

    def postfix(self, node):
        # .xyzw / .rgba 取分量
        while True:
            tok = self.peek()
            if tok[1] == "." and self.peek(1)[0] == "ident":
                self.eat(".")
                swz = self.eat()[1]
                node = ("swz", node, swz)
                continue
            return node


# ---------------------------------------------------------------- 数值求值

def _idx(c):
    return "xyzw".index(c) if c in "xyzw" else "rgba".index(c)


class Eval:
    def __init__(self, env, aa=1.0 / 256.0):
        self.env = env
        self.aa = aa

    # 值统一成 float 或 tuple
    @staticmethod
    def _f(v):
        return v[0] if isinstance(v, tuple) else v

    def call(self, name, a):
        f = self._f
        n = name
        if n in ("float", "half"):
            return f(a[0])
        if n in ("vec2", "float2"):
            return tuple(f(x) for x in (a if len(a) == 2 else (a[0], a[0])))
        if n in ("vec3", "float3"):
            return tuple(f(x) for x in (a if len(a) == 3 else (a[0], a[0], a[0])))
        if n in ("vec4", "float4"):
            if len(a) == 4:
                return tuple(f(x) for x in a)
            if len(a) == 3:
                return (f(a[0]), f(a[1]), f(a[2]), 1.0)
            return (f(a[0]), f(a[0]), f(a[0]), f(a[0]))
        if n == "fma":
            x, y, z = f(a[0]), f(a[1]), f(a[2])
            return x * y + z
        if n in ("dp2_f32",):
            x, y = a
            return sum(p * q for p, q in zip(x, y))
        if n in ("dp3_f32",):
            x, y = a
            return sum(p * q for p, q in zip(x, y))
        if n in ("dp4_f32",):
            x, y = a
            return sum(p * q for p, q in zip(x, y))
        if n in ("spvNClamp", "clamp", "saturate"):
            lo, hi = (0.0, 1.0) if n in ("spvNClamp", "saturate") and len(a) == 1 else (f(a[1]), f(a[2]))
            v = f(a[0])
            return max(lo, min(hi, v))
        if n in ("spvNMax", "max"):
            return max(f(a[0]), f(a[1])) if len(a) > 1 else f(a[0])
        if n == "min":
            return min(f(a[0]), f(a[1]))
        if n == "abs":
            v = a[0]
            return tuple(abs(x) for x in v) if isinstance(v, tuple) else abs(v)
        if n == "sqrt":
            return math.sqrt(max(f(a[0]), 0.0))
        if n == "inversesqrt":
            return 1.0 / math.sqrt(max(f(a[0]), 1e-12))
        if n == "length":
            v = a[0]
            return math.sqrt(sum(x * x for x in v)) if isinstance(v, tuple) else abs(v)
        if n == "normalize":
            v = a[0]
            m = math.sqrt(sum(x * x for x in v)) or 1.0
            return tuple(x / m for x in v)
        if n == "sin":
            return math.sin(f(a[0]))
        if n == "cos":
            return math.cos(f(a[0]))
        if n == "roundEven" or n == "round":
            return float(round(f(a[0])))
        if n in ("fract", "frac"):
            v = f(a[0])
            return v - math.floor(v)
        if n == "step":
            return 1.0 if f(a[1]) >= f(a[0]) else 0.0
        if n == "lerp":
            t = f(a[2])
            x, y = a[0], a[1]
            if isinstance(x, tuple):
                return tuple(p + (q - p) * t for p, q in zip(x, y))
            return x + (y - x) * t
        if n in ("dFdx", "dFdy", "ddx", "ddy"):
            return self.aa
        raise ValueError("未实现的内建函数: " + n)

    def ev(self, node):
        kind = node[0]
        if kind == "num":
            return node[1]
        if kind == "var":
            if node[1] in self.env:
                return self.env[node[1]]
            raise KeyError(node[1])
        if kind == "call":
            return self.call(node[1], [self.ev(x) for x in node[2]])
        if kind == "swz":
            v = self.ev(node[1])
            idx = _idx(node[2][0])
            if isinstance(v, tuple):
                return tuple(v[_idx(c)] for c in node[2]) if len(node[2]) > 1 else v[idx]
            return v
        if kind == "un":
            v = self.ev(node[2])
            if node[1] == "-":
                return tuple(-x for x in v) if isinstance(v, tuple) else -v
            if node[1] == "!":
                return 0.0 if self._f(v) != 0.0 else 1.0
            return v
        if kind == "bin":
            op = node[1]
            x = self._f(self.ev(node[2]))
            y = self._f(self.ev(node[3]))
            if op == "+": return x + y
            if op == "-": return x - y
            if op == "*": return x * y
            if op == "/": return x / y if y != 0 else 0.0
            if op == "%": return x % y if y != 0 else 0.0
            if op == "<": return 1.0 if x < y else 0.0
            if op == "<=": return 1.0 if x <= y else 0.0
            if op == ">": return 1.0 if x > y else 0.0
            if op == ">=": return 1.0 if x >= y else 0.0
            if op == "==": return 1.0 if x == y else 0.0
            if op == "!=": return 1.0 if x != y else 0.0
            if op == "&&": return 1.0 if (x != 0 and y != 0) else 0.0
            if op == "||": return 1.0 if (x != 0 or y != 0) else 0.0
            raise ValueError("未实现的运算符: " + op)
        if kind == "?:":
            return self.ev(node[1 + (1 if self._f(self.ev(node[1])) != 0 else 2)])
        raise ValueError("未知节点: " + kind)



# ---------------------------------------------------------------- 贴图采样打桩
# 把 texture(sampler2D(t0,s2), uv) / tex2D(_IconTex, uv) 整体换成一个环境变量 tex_<贴图名>，
# 这样"同一份采样值"可以同时喂给原版与端口，隔离算式本身与输入约定的差异。
def neutralize_tex(src):
    out = ""
    i = 0
    while True:
        cands = [(src.find("texture(sampler2D(", i), "glsl"), (src.find("tex2D(", i), "hlsl")]
        cands = [c for c in cands if c[0] >= 0]
        if not cands:
            return out + src[i:]
        pos, kind = min(cands)
        out += src[i:pos]
        # 找配对的右括号
        j = src.find("(", pos)
        depth, k = 0, j
        while k < len(src):
            if src[k] == "(":
                depth += 1
            elif src[k] == ")":
                depth -= 1
                if depth == 0:
                    break
            k += 1
        inner = src[j + 1:k]
        if kind == "glsl":
            m = re.match(r"\s*sampler2D\(\s*([A-Za-z_0-9]+)", inner)
            name = m.group(1) if m else "t?"
        else:
            name = re.split(r"[,\s]+", inner.strip())[0]
        out += "tex_" + name
        i = k + 1


# ---------------------------------------------------------------- 文件解析

GLSL_ASSIGN = re.compile(r"^\s*(?:precise\s+)?(float|vec2|vec3|vec4|bool|int|uint)\s+(_\w+)\s*=\s*(.+);\s*$")
PORT_ASSIGN = re.compile(r"^\s*(?:float|float2|float3|float4|half|half2|half3|half4)?\s*([A-Za-z_]\w*)\s*=\s*(.+);\s*$")
SKIP_PORT = ("if", "for", "while", "return", "else", "switch", "case", "break", "continue")


def load_glsl(path):
    out = {}
    for line in open(path, encoding="utf-8", errors="ignore"):
        m = GLSL_ASSIGN.match(line)
        if m:
            out[m.group(2).strip()] = neutralize_tex(m.group(3).strip())
    return out


def load_port(path):
    out = {}
    raw = []
    for line in open(path, encoding="utf-8", errors="ignore"):
        s = line.split("//")[0].rstrip()
        if not s.strip():
            continue
        raw.append(s)
    # 跨行拼接：以 ';' 结尾才算一条语句
    buf = ""
    for s in raw:
        if any(s.strip().startswith(k) for k in SKIP_PORT) and not buf:
            continue
        if s.strip() in ("{", "}") or s.strip().endswith("{"):
            buf = ""
            continue
        buf = (buf + " " + s.strip()) if buf else s
        if ";" in buf:
            buf = buf.strip()
            m = PORT_ASSIGN.match(buf)
            if m and m.group(2).strip():
                name, rhs = m.group(1), m.group(2).strip()
                if name not in out:
                    out[name] = neutralize_tex(rhs)
            buf = ""
    return out


LIT = re.compile(r"(?<![\w.])(\d+\.\d+(?:[eE][+-]?\d+)?)(?![\w.])")
COLLECT = set()   # 闭包内出现的字面数（--const 用）


def resolve(name, table, env, cache, evaluator):
    """递归求值：名字 → 表里的 RHS；表里没有的走 env。"""
    if name in cache:
        return cache[name]
    if name in env:
        return env[name]
    if name in table:
        pass
    elif "." in name and all(ch in "xyzwrgba" for ch in name.split(".")[-1]):
        base, _, swz = name.rpartition(".")
        v = resolve(base, table, env, cache, evaluator)
        if isinstance(v, tuple):
            return v[_idx(swz[0])] if len(swz) == 1 else tuple(v[_idx(c)] for c in swz)
        return v
    if name in table:
        rhs = table[name]
        for m in LIT.finditer(rhs):
            COLLECT.add(round(float(m.group(1)), 6))
        try:
            node = Parser(tokenize(rhs)).parse()
            val = eval_node(node, table, env, cache, evaluator)
        except Exception as e:
            raise ValueError("求值 " + name + " = " + rhs + " 失败: " + str(e))
        cache[name] = val
        return val
    if name in env:
        return env[name]
    raise KeyError(name)


def eval_node(node, table, env, cache, evaluator):
    kind = node[0]
    if kind == "var":
        return resolve(node[1], table, env, cache, evaluator)
    if kind == "num":
        return node[1]
    if kind == "swz":
        v = eval_node(node[1], table, env, cache, evaluator)
        if isinstance(v, tuple):
            if len(node[2]) == 1:
                return v["xyzw".index(node[2])]
            return tuple(v["xyzw".index(c)] for c in node[2])
        return v
    if kind == "un":
        v = eval_node(node[2], table, env, cache, evaluator)
        if node[1] == "-":
            return tuple(-x for x in v) if isinstance(v, tuple) else -v
        if node[1] == "!":
            return 0.0 if (v[0] if isinstance(v, tuple) else v) != 0 else 1.0
        return v
    if kind == "bin":
        x = eval_node(node[2], table, env, cache, evaluator)
        y = eval_node(node[3], table, env, cache, evaluator)
        return Eval._bin(node[1], x, y)
    if kind == "?:":
        c = eval_node(node[1], table, env, cache, evaluator)
        c = c[0] if isinstance(c, tuple) else c
        return eval_node(node[2] if c != 0 else node[3], table, env, cache, evaluator)
    if kind == "call":
        args = [eval_node(a, table, env, cache, evaluator) for a in node[2]]
        return evaluator.call(node[1], args)
    raise ValueError("未知节点 " + kind)


def _bin(op, x, y):
    if isinstance(x, tuple) != isinstance(y, tuple):
        t, sc = (x, y) if isinstance(x, tuple) else (y, x)
        if op == "+":
            return tuple(v + sc for v in t)
        if op == "-":
            return tuple(v - sc for v in t) if isinstance(x, tuple) else tuple(sc - v for v in t)
        if op == "*":
            return tuple(v * sc for v in t)
        if op == "/":
            return tuple(v / sc for v in t) if isinstance(x, tuple) else tuple(sc / v for v in t)
    if isinstance(x, tuple) and isinstance(y, tuple):
        if op in ("+", "-", "*"):
            fn = {"+": lambda a, b: a + b, "-": lambda a, b: a - b, "*": lambda a, b: a * b}[op]
            return tuple(fn(a, b) for a, b in zip(x, y))
        return tuple(xi[0] if False else (xi / yi if yi else 0.0) for xi, yi in zip(x, y)) if op == "/" else _bin(op, x[0], y[0])
    fx, fy = x, y
    if op == "+": return fx + fy
    if op == "-": return fx - fy
    if op == "*": return fx * fy
    if op == "/": return fx / fy if fy != 0 else 0.0
    if op == "%": return fx % fy if fy != 0 else 0.0
    if op == "<": return 1.0 if fx < fy else 0.0
    if op == "<=": return 1.0 if fx <= fy else 0.0
    if op == ">": return 1.0 if fx > fy else 0.0
    if op == ">=": return 1.0 if fx >= fy else 0.0
    if op == "==": return 1.0 if fx == fy else 0.0
    if op == "!=": return 1.0 if fx != fy else 0.0
    if op == "&&": return 1.0 if (fx != 0 and fy != 0) else 0.0
    if op == "||": return 1.0 if (fx != 0 or fy != 0) else 0.0
    raise ValueError("未实现的运算符 " + op)


Eval._bin = staticmethod(_bin)


# ---------------------------------------------------------------- 用例登记
# 只登记"能在纯数值上等价判定"的量：不依赖贴图采样、不依赖逐像素随机数哈希的确定性中间量。
CASES = [
    dict(
        label="CardShaderTest 光环权重（用户说'圆盘偏上'那圈）",
        glsl="shader_extract/glsl_hifi/Custom__CardShaderTest__16_PS.glsl",
        glsl_node="_348",
        port="Assets/Shaders/Common/CardAlbedo.cginc",
        port_var="ring",
        hsi=0.0, chest=0.0,
    ),
    dict(
        label="CardShaderTest 插画 UV（含 pivot/zoom）",
        glsl="shader_extract/glsl_hifi/Custom__CardShaderTest__16_PS.glsl",
        glsl_node="_246",
        port="Assets/Shaders/Common/CardAlbedo.cginc",
        port_var="iconUv.y",
        hsi=0.0, chest=0.0,
    ),
    dict(
        label="CardShaderTest 内框遮罩（0.1168/0.8832 × 0.03/0.97 + 顶带挖洞）",
        glsl="shader_extract/glsl_hifi/Custom__CardShaderTest__16_PS.glsl",
        glsl_node="_435",
        port="Assets/Shaders/Common/CardAlbedo.cginc",
        port_var="frame",
        hsi=0.0, chest=0.0,
    ),
    dict(
        label="BoosterShader 圆点（封面中央徽章环）",
        glsl="shader_extract/glsl_hifi/Custom__BoosterShader__08_PS.glsl",
        glsl_node="_267",
        port="Assets/Shaders/Common/BoosterAlbedo.cginc",
        port_var="circle",
        hsi=0.0, chest=0.0,
    ),
]

GRID = [i / 12.0 for i in range(13)]


def run_case(c, port_override=None, verbose=True):
    glsl_tab = load_glsl(c["glsl"])
    port_tab = load_port(c["port"])
    if port_override:
        for k, v in port_override.items():
            port_tab[k] = v
    ev = Eval({})
    worst = 0.0
    worst_at = None
    rows = []
    for u in GRID:
        for v in GRID:
            genv = {"TEXCOORD": (u, v), "TEXCOORD.x": u, "TEXCOORD.y": v,
                    "_208": u, "_215": v, "_224": 1 / 256.0, "_225": 1 / 256.0,
                    "cb0._m19.x": c["hsi"], "cb0._m19.y": c["chest"],
                    "cb0._m6": (0.7736, 0.643, 0.1861), "cb0._m13": (1.0, 1.0, 1.0),
                    "tex_t0": (1.0, 1.0, 1.0, 1.0), "tex_t1": (1.0, 1.0, 1.0, 1.0)}
            penv = {"uv": (u, v), "jx": u, "jy": v, "d1": 0.0, "d2": 0.0,
                    "aaU": 1 / 128.0, "aaV": 1 / 128.0,
                    "_HasSecondaryIcon": c["hsi"], "_IsChest": c["chest"],
                    "_Foil": -1.17, "_ShineStrength": 1.0, "_Time": (0, 0, 0),
                    "tex__IconTex": (1.0, 1.0, 1.0, 1.0), "tex__SecondaryTex": (1.0, 1.0, 1.0, 1.0)}
            try:
                gv = resolve(c["glsl_node"], glsl_tab, genv, {}, ev)
            except Exception as e:
                return False, "原版求值失败: " + str(e), []
            try:
                pv = resolve(c["port_var"], port_tab, penv, {}, ev)
            except Exception as e:
                return False, "端口求值失败: " + str(e), []
            g = gv[0] if isinstance(gv, tuple) else gv
            p = pv[0] if isinstance(pv, tuple) else pv
            d = abs(g - p)
            if d > worst:
                worst, worst_at = d, (u, v, g, p)
            if d > 1e-4:
                rows.append((u, v, g, p, d))
    ok = worst < 1e-4
    msg = "maxΔ=" + ("%.6f" % worst) + (" @uv=(%.3f,%.3f) 原版=%.4f 端口=%.4f" % worst_at if worst_at else "")
    return ok, msg, rows


def const_audit(c):
    global COLLECT
    u = GRID[3]
    ev = Eval({})
    genv = {"TEXCOORD": (u, u), "TEXCOORD.x": u, "TEXCOORD.y": u, "_208": u, "_215": u,
            "cb0._m19.x": c["hsi"], "cb0._m19.y": c["chest"]}
    penv = {"uv": (u, u), "jx": u, "jy": u, "d1": 0.0, "d2": 0.0,
            "_HasSecondaryIcon": c["hsi"], "_IsChest": c["chest"]}
    COLLECT = set()
    try:
        resolve(c["glsl_node"], load_glsl(c["glsl"]), genv, {}, ev)
    except Exception:
        pass
    gset, COLLECT = set(COLLECT), set()
    try:
        resolve(c["port_var"], load_port(c["port"]), penv, {}, ev)
    except Exception:
        pass
    pset = set(COLLECT)
    return sorted(gset - pset), sorted(pset - gset)


def const_audit_FILE(c):
    nums = {}
    for path, tag in ((c["glsl"], "glsl"), (c["port"], "port")):
        txt = open(path, encoding="utf-8", errors="ignore").read()
        for m in re.finditer(r"(?<![\w.])(\d+\.\d+(?:[eE][+-]?\d+)?)", txt):
            val = round(float(m.group(1)), 6)
            nums.setdefault(val, {"glsl": 0, "port": 0})[tag] += 1
    only_glsl = [k for k, v in nums.items() if v["glsl"] and not v["port"]]
    only_port = [k for k, v in nums.items() if v["port"] and not v["glsl"]]
    return only_glsl, only_port


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--selfcheck", action="store_true", help="用修复前的 ringP 验证工具能报错")
    ap.add_argument("--const", action="store_true", help="同时做常量多重集审计")
    ap.add_argument("--tex", action="store_true", help="第 2 层：贴图输入约定对比")
    ap.add_argument("--tex-real", action="store_true", help="第 2 层：用真实卡图 Coin/Bush/Wood/Rock")
    ap.add_argument("--tex-bad", action="store_true", help="反证：把 w0 回退成 s0.a*inXY，应报 FAIL")
    ap.add_argument("--verbose", action="store_true")
    a = ap.parse_args()

    if a.tex_real:
        return tex_real_main(a.verbose)
    if a.tex:
        return tex_main(a.verbose, a.tex_bad)

    fail = 0
    for c in CASES:
        override = None
        label = c["label"]
        if a.selfcheck and "光环" in label:
            # 修复前的写法：漏掉 +pivot
            override = {"ringP": "float2((1.0 - jx - 0.5) * zoom, (1.0 - jy - pivot) * zoom - 0.5)"}
            label += " [修复前]"
        ok, msg, rows = run_case(c, override)
        print(("PASS " if ok else "FAIL ") + label)
        print("      " + msg)
        if rows and a.verbose:
            for r in rows[:5]:
                print("       uv=(%.3f,%.3f) glsl=%.5f port=%.5f Δ=%.5f" % r)
        if not ok:
            fail += 1
        if a.const:
            og, op = const_audit(c)
            if og:
                print("      原版有、端口没有的字面数: " + ", ".join("%g" % x for x in sorted(og)[:12]))
            if op:
                print("      端口有、原版没有的字面数: " + ", ".join("%g" % x for x in sorted(op)[:12]))

    if booster_check():
        fail += 1
    total = len(CASES) + 1
    print("\n结果: %d/%d PASS" % (total - fail, total))
    return 1 if fail else 0



# ---------------------------------------------------------------- 第 2 层：贴图输入约定
# 同一份算式，分别喂"原版纹理约定"和"我们导出的 PNG 约定"，输出差多少。
TEX_GBASE = {
    "_208": None, "_215": None,
    "_224": 1.0 / 256.0, "_225": 1.0 / 256.0,
    "_316": 0.0, "_321": 0.0,
    "cb0._m6": (0.7736, 0.643, 0.1861),    # _Color (CardFront)
    "cb0._m13": (1.0, 1.0, 1.0),           # _IconColor
    "cb0._m8": (1.0, 1.0, 1.0),            # _Color2
    "cb0._m18": (1.0, 1.0, 1.0),
    "cb0._m19": (0.0, 0.0),                # (hsi, isChest)
}
TEX_PBASE = {
    "_Color": (0.7736, 0.643, 0.1861),
    "_IconColor": (1.0, 1.0, 1.0),
    "_Color2": (1.0, 1.0, 1.0),
    "_BorderColor": (0.0, 0.0, 0.0),
    "_HasSecondaryIcon": 0.0, "_IsChest": 0.0,
    "_Foil": -1.17, "_Damaged": 0.0,
    "_ShineStrength": 1.0, "_SparkleIntensity": 0.0,
}


def quad(r, a):
    return (r, 0.0, 0.0, a)      # (x,y,z) 与 r 无关，只关心 .x=r、.w=a


def tex_env(u, v, s0, s1, side):
    if side == "glsl":
        e = dict(TEX_GBASE)
        e.update({"TEXCOORD": (u, v), "TEXCOORD.x": u, "TEXCOORD.y": v,
                  "_208": u, "_215": v, "tex_t0": s0, "tex_t1": s1,
                  "cb0._m19": (0.0, 0.0)})
        return e
    e = dict(TEX_PBASE)
    e.update({"uv": (u, v), "jx": u, "jy": v, "d1": 0.0, "d2": 0.0,
              "aaU": 1.0 / 128.0, "aaV": 1.0 / 128.0,
              "tex__IconTex": s0, "tex__SecondaryTex": s1,
              "_Time": (0.0, 0.0, 0.0), "viewDir": (0.0, 0.0, 1.0)})
    return e


def cmp_val(g, p):
    if isinstance(g, tuple) or isinstance(p, tuple):
        gg = g if isinstance(g, tuple) else (g,) * 3
        pp = p if isinstance(p, tuple) else (p,) * 3
        return max(abs(a - b) for a, b in zip(gg, pp))
    return abs(g - p)


def build_bg(seed):
    """造一张"原版约定"的卡图: 白底不透明, 墨色区 r=0.388, 形状用圆盘。"""
    art = []
    for i in range(len(GRID)):
        row = []
        for j in range(len(GRID)):
            x, y = i / (len(GRID) - 1), j / (len(GRID) - 1)
            d = ((x - 0.5) ** 2 + (y - 0.55) ** 2) ** 0.5
            ink = d < 0.22
            r = 0.388 if ink else 1.0
            row.append((r, 1.0))          # (r, a) —— 原版: 始终 a=1
        art.append(row)
    return art


def run_tex_case(label, pairs, s0_glsl, s0_port, s1_glsl, s1_port, gfile, pfile, verbose=False, override=None):
    gt, pt = load_glsl(gfile), load_port(pfile)
    if override:
        for k, v in override.items():
            pt[k] = v
    ev = Eval({})
    worst, at = 0.0, None
    rows = []
    for gi, u in enumerate(GRID):
        for gj, v in enumerate(GRID):
            genv = tex_env(u, v, quad(*s0_glsl[gi][gj]), quad(*s1_glsl[gi][gj]), "glsl")
            penv = tex_env(u, v, quad(*s0_port[gi][gj]), quad(*s1_port[gi][gj]), "port")
            for gnode, pvar in pairs:
                try:
                    gv = resolve(gnode, gt, genv, {}, ev)
                    pv = resolve(pvar, pt, penv, {}, ev)
                except Exception as e:
                    rows.append((u, v, str(e), 0.0))
                    return False, "求值失败: " + str(e), rows, worst
                d = cmp_val(gv, pv)
                if d > worst:
                    worst, at = d, (u, v, gnode, pvar, gv, pv)
                if d > 1e-4:
                    rows.append((u, v, gnode, pvar, d))
    ok = worst < 1e-4
    msg = "maxΔ=%.6f" % worst + ((" @uv=(%.2f,%.2f) %s vs %s 原版=%.4f 端口=%.4f" % at) if at and not ok else "")
    return ok, msg, rows, worst


def tex_main(verbose, bad=False):
    gfile = "shader_extract/glsl_hifi/Custom__CardShaderTest__16_PS.glsl"
    pfile = "Assets/Shaders/Common/CardAlbedo.cginc"
    pairs = [("_399", "c2.x"), ("_400", "c2.y"), ("_401", "c2.z")]

    art = build_bg(0)                     # 原版约定：白底不透明，墨 r=0.388
    # "我们的 PNG" 约定：透明底，透明区 rgb≈0.031 / a=0，墨色区 r≈0.388 / a=1
    our = []
    for row in art:
        our.append([(r if r < 0.9 else 0.031, 1.0 if r < 0.9 else 0.0) for (r, a) in row])

    print("第 2 层 · 贴图输入约定")
    ok1, msg1, _, w1 = run_tex_case("A) 两边都喂原版约定(白底不透明)", pairs, art, art, art, art, gfile, pfile, verbose)
    print(("PASS " if ok1 else "FAIL ") + "A) 两边都喂原版约定(白底不透明)")
    print("      " + msg1)

    if bad:
        print("B) 回退到 v1.13 的 w0=s0.a*inXY 做反证")
        _, msg3, _, w3 = run_tex_case("bad", pairs, art, our, art, art, gfile, pfile, verbose, override={"w0": "s0.a * inXY"})
        print(("FAIL " if w3 > 1e-4 else "PASS ") + "B') 回退版（应当 FAIL）")
        print("      " + msg3)
    else:
        ok2, msg2, _, w2 = run_tex_case("B) 原版喂约定A / 端口喂我们的透明底 PNG", pairs, art, our, art, art, gfile, pfile, verbose)
        print(("FAIL " if not ok2 else "PASS ") + "B) 原版喂约定A / 端口喂我们的透明底 PNG（同一算式、不同输入约定，必须同像素）")
        print("      " + msg2)
    return 0


def tex_real_main(verbose=False):
    """用真实导出的卡图跑第 2 层：原版约定 = 把透明底 PNG 压到白底上（a=1），端口 = 原样喂。"""
    try:
        from PIL import Image
    except ImportError:
        print("缺 PIL")
        return 1
    gfile = "shader_extract/glsl_hifi/Custom__CardShaderTest__16_PS.glsl"
    pfile = "Assets/Shaders/Common/CardAlbedo.cginc"
    pairs = [("_399", "c2.x"), ("_400", "c2.y"), ("_401", "c2.z")]
    gt, pt = load_glsl(gfile), load_port(pfile)
    ev = Eval({})
    print("第 2 层 · 真实卡图（%d × %d 采样）" % (len(GRID), len(GRID)))
    bad = 0
    for name in ("Coin", "Bush", "Wood", "Rock"):
        path = "Assets/Texture2D/%s.png" % name
        try:
            im = Image.open(path).convert("RGBA")
        except Exception as e:
            print("  跳过 %s: %s" % (name, e))
            continue
        n = len(GRID)
        worst, at = 0.0, None
        for iu, u in enumerate(GRID):
            for iv, v in enumerate(GRID):
                px = im.getpixel((min(im.width - 1, int(u * im.width)), min(im.height - 1, int(v * im.height))))
                r, a = px[0] / 255.0, px[3] / 255.0
                r_eq = r * a + (1.0 - a)          # 压到白底 = 原版那张不透明灰度稿
                genv = tex_env(u, v, quad(r_eq, 1.0), quad(1.0, 1.0), "glsl")
                penv = tex_env(u, v, quad(r, a), quad(1.0, 1.0), "port")
                for gnode, pvar in pairs:
                    try:
                        gv = resolve(gnode, gt, genv, {}, ev)
                        pv = resolve(pvar, pt, penv, {}, ev)
                    except Exception as e:
                        print("  求值失败 %s: %s" % (name, e))
                        return 1
                    d = cmp_val(gv, pv)
                    if d > worst:
                        worst, at = d, (u, v, gnode, gv, pv)
        tag = "PASS" if worst < 1e-4 else "FAIL"
        print(("  %s %-5s maxΔ=%.6f" % (tag, name, worst)) +
              ("" if worst < 1e-4 else " @uv=(%.2f,%.2f) 原版=%.4f 端口=%.4f" % at))
        if worst >= 1e-4:
            bad += 1
    return 1 if bad else 0



def booster_check():
    """卡包封面 albedo：原版 t0=White(未绑定默认白)、t1=白线透明底；端口 t1 的线宽取自 alpha。"""
    gt = load_glsl("shader_extract/glsl_hifi/Custom__BoosterShader__08_PS.glsl")
    pt = load_port("Assets/Shaders/Common/BoosterAlbedo.cginc")
    pt["rain"] = "tex__IconTex"
    pt["__out"] = "albedo * frame"
    DARK, BLACK = (0.124, 0.127, 0.217), (0.0, 0.0, 0.0)
    pairs = [("_321", "__out.x"), ("_322", "__out.y"), ("_323", "__out.z")]
    ev = Eval({})
    worst, at, n = 0.0, None, 0
    for u in GRID:
        for v in GRID:
            for a in (0.0, 1.0):
                genv = {"TEXCOORD": (u, v), "TEXCOORD.x": u, "TEXCOORD.y": v,
                        "_185": u, "_191": v, "_200": 1 / 256.0, "_201": 1 / 256.0,
                        "tex_t0": (1.0, 1.0, 1.0, 1.0), "tex_t1": (a, a, a, 1.0),
                        "cb0._m6": DARK, "cb0._m8": BLACK, "cb0._m11": (1.0, 1.0, 1.0),
                        "cb1._m4": (0.0, 0.0, 0.0)}
                penv = {"uv": (u, v), "jx": u, "jy": v, "d1": 0.0, "d2": 0.0, "_HasIcon": 1.0,
                        "_Color": DARK, "_Color2": BLACK, "_IconColor": (1.0, 1.0, 1.0),
                        "tex__IconTex": (0.0, 0.0, 0.0, a), "_Time": (0.0, 0.0, 0.0)}
                for gnode, pvar in pairs:
                    g = resolve(gnode, gt, genv, {}, ev)
                    p = resolve(pvar, pt, penv, {}, ev)
                    d = abs(g - p)
                    if d > 1e-4:
                        n += 1
                    if d > worst:
                        worst, at = d, (round(u, 2), round(v, 2), a, gnode, round(g, 4), round(p, 4))
    ok = worst < 1e-4
    print(("PASS " if ok else "FAIL ") + "BoosterShader 封面 albedo（矩形内 _Color 垫底 + 白线半加）")
    print("      maxΔ=%.6f 差异点=%d/%d%s" % (worst, n, 3 * len(GRID) * len(GRID) * 2,
                                          "" if ok else " @%s" % (at,)))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
