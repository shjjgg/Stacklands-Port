#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""数值等价判定：把"逐指令指纹比对"里配好对的语句，真正求值比一遍。

输入:
  shader_extract/insn_diff.json   (tools/shader_insn_diff.py 产出, 每条含 原版表达式 + 端口变量名)
  Assets/Shaders/**/*.shader      (端口 HLSL, 用于把变量名解析成表达式)

做法:
  1. 端口侧: 建"变量 -> 右值表达式"索引, 递归展开到表达式树;
  2. 原版侧: 直接取 insn_diff 里的 SSA 表达式文本;
  3. 两侧都用 sympy 解析 (fma/lerp/saturate/step/frac/sin/... 有定义, 未知的判 UNKNOWN);
  4. 符号集相同 -> 直接比; 只差少量符号 -> 按出现顺序自动配对(标记 AUTO_BIND);
  5. expand/simplify 判严格等价, 再用随机点数值采样算 max|diff|;
  6. 输出 docs/shader_numeric_equivalence.md

用法:
  python3 tools/shader_numdiff.py            # 全量
  python3 tools/shader_numdiff.py --shader BoosterShader
"""
import argparse
import json
import os
import random
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
INSN = os.path.join(ROOT, "shader_extract", "insn_diff.json")
PORT_DIRS = [os.path.join(ROOT, "Assets", "Shaders")]
OUT_MD = os.path.join(ROOT, "docs", "shader_numeric_equivalence.md")
PAIRS = os.path.join(ROOT, "tools", "shader_pairs.json")

SAMPLES = 400

try:
    import sympy as sp
except Exception as e:  # pragma: no cover
    print("需要 sympy: " + str(e)); sys.exit(2)

# ---- sympy 侧的函数定义 ----
def _fma(a, b, c): return a * b + c
def _lerp(a, b, t): return a + (b - a) * t
def _saturate(x): return sp.Min(sp.Max(x, 0), 1)
def _step(e, x): return sp.Piecewise((0, x < e), (1, True))
FUNCS = {
    "fma": _fma, "mix": _lerp, "lerp": _lerp,
    "saturate": _saturate, "clamp": lambda x, a, b: sp.Min(sp.Max(x, a), b),
    "step": _step, "smoothstep": lambda a, b, x: sp.Min(sp.Max((x - a) / (b - a), 0), 1),
    "frac": lambda x: x - sp.floor(x), "fract": lambda x: x - sp.floor(x),
    "abs": sp.Abs, "min": sp.Min, "max": sp.Max,
    "sin": sp.sin, "cos": sp.cos, "tan": sp.tan,
    "sqrt": sp.sqrt, "exp": sp.exp, "exp2": lambda x: sp.Pow(2, x),
    "log": sp.log, "log2": lambda x: sp.log(x, 2), "pow": sp.Pow,
    "floor": sp.floor, "ceil": sp.ceiling, "roundEven": lambda x: sp.floor(x + sp.Rational(1, 2)),
    "rcp": lambda x: 1 / x, "sign": sp.sign,
    "dp2_f32": lambda a, b: a * b, "dp3_f32": lambda a, b: a * b, "dp4_f32": lambda a, b: a * b,
}
# 无法建模的东西(采样/导数/位运算/结构化), 一律判 UNKNOWN
OPAQUE = re.compile(
    r"tex2D|texture|sampler|SAMPLE|ddx|ddy|fwidth|SPIRV|spv|uvec|uint|bit|discard|"
    r"demote|barrier|interpolate|BitCast|asfloat|asuint|_m[0-9]+\.|cb[0-9]+\.", re.I)

SANITIZE = re.compile(r"[^A-Za-z0-9_]")


def sanitize(name):
    """把 cb1._m4 / TEXCOORD0.x 变成合法 sympy 符号名, 保持一一对应。"""
    return SANITIZE.sub("_", name).strip("_")


# ---- 端口侧: 变量 -> 表达式 索引 ----
ASSIGN = re.compile(
    r"(?:return|precise\s+[A-Za-z0-9_]+\s|[A-Za-z0-9_]+\s+[A-Za-z0-9_]+\s+)*"
    r"([_A-Za-z][_A-Za-z0-9.]*)\s*=\s*([^;{}]+);")
RETURN = re.compile(r"return\s+([^;]+);")


def strip_comments(text):
    text = re.sub(r"//[^\n]*", "", text)
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return text


def build_port_index():
    idx = {}
    files = []
    for base in PORT_DIRS:
        for root, _dirs, names in os.walk(base):
            for n in names:
                if n.endswith((".shader", ".cginc", ".hlsl")):
                    files.append(os.path.join(root, n))
    for fp in files:
        txt = strip_comments(open(fp, encoding="utf-8", errors="replace").read())
        for m in ASSIGN.finditer(txt):
            name, expr = m.group(1).strip(), m.group(2).strip()
            if not expr or expr.startswith(("if", "for", "while")):
                continue
            idx.setdefault(name, (expr, os.path.basename(fp)))
        for m in RETURN.finditer(txt):
            idx.setdefault("@return@" + os.path.basename(fp), (m.group(1).strip(), os.path.basename(fp)))
    return idx


def resolve(idx, name, depth=0, seen=None):
    """递归展开端口本地变量, 返回可解析的表达式文本。"""
    if seen is None:
        seen = set()
    if depth > 8 or name in seen or name not in idx:
        return sanitize(name)
    seen = seen | {name}
    expr = idx[name][0]
    # 把表达式里出现的"已知本地变量"替换成它的右值
    def repl(m):
        tok = m.group(0)
        if tok in idx and tok != name:
            return "(" + resolve(idx, tok, depth + 1, seen) + ")"
        return tok
    return re.sub(r"[_A-Za-z][_A-Za-z0-9.]*", repl, expr)


# ---- sympy 解析 ----
def to_sympy(text):
    text = re.sub(r"([0-9]+)f\b", r"\1", text)          # 1.0f -> 1.0
    text = re.sub(r"\btrue\b", "1", text)
    text = re.sub(r"\bfalse\b", "0", text)
    # 向量构造 vec3(...) / float2(...) -> 取平均(仅当全是标量时无意义, 直接放弃)
    if re.search(r"\b(vec[234]|float[234]|half[234]|fixed[234]|int[234])\s*\(", text):
        raise ValueError("vector-ctor")
    # swizzle: a.b -> a_b ; cb1._m4 -> cb1__m4
    text = re.sub(r"([_A-Za-z][_A-Za-z0-9]*)\.([_A-Za-z][_A-Za-z0-9]*)", r"\1_\2", text)
    text = re.sub(r"\.\s*[xyzwrgbaxyz]\b", "", text)      # 残留的单分量, 去掉
    text = text.replace("&&", " & ").replace("||", " | ").replace("!", " not ")
    local = dict(FUNCS)
    try:
        return sp.sympify(text, locals=local, evaluate=True)
    except Exception:
        return None


def symbols_of(expr):
    return {str(s) for s in expr.free_symbols} if expr is not None else set()


def numeric_maxdiff(a, b, syms):
    """在随机点上求值, 返回 max|diff| (失败返回 None)。"""
    if not syms:
        try:
            return float(abs(complex(sp.N(a - b))))
        except Exception:
            return None
    try:
        f = sp.lambdify(sorted(syms, key=str), [a, b], modules="numpy")
    except Exception:
        return None
    worst = 0.0
    rnd = random.Random(12345)
    for _ in range(SAMPLES):
        vals = []
        for s in sorted(syms, key=str):
            vals.append(rnd.uniform(0.0, 1.0))
        try:
            va, vb = f(*vals)
        except Exception:
            return None
        try:
            d = abs(float(va) - float(vb))
        except Exception:
            return None
        if d != d:                                  # NaN
            return None
        worst = max(worst, d)
    return worst


def judge(orig_expr, port_expr_text):
    if OPAQUE.search(orig_expr) or OPAQUE.search(port_expr_text):
        return "UNKNOWN", None, "含采样/导数/位运算"
    try:
        a = to_sympy(orig_expr)
        b = to_sympy(port_expr_text)
    except Exception:
        return "UNKNOWN", None, "向量构造/非法表达式"
    if a is None or b is None:
        return "UNKNOWN", None, "解析失败"
    sa, sb = symbols_of(a), symbols_of(b)
    bind = {}
    if sa != sb:
        only_a, only_b = sorted(sa - sb), sorted(sb - sa)
        # 符号集不同就不猜(按顺序自动配对会被 insn_diff 的形状配对带偏, 产出假阳性)
        return "UNKNOWN", None, "符号不成对:" + ",".join(sorted(only_a) + sorted(only_b))
    tag = ""
    diff = sp.expand(a - b)
    if diff == 0:
        return "等价", 0.0, tag
    try:
        if sp.simplify(diff) == 0:
            return "等价", 0.0, tag
    except Exception:
        pass
    md = numeric_maxdiff(a, b, sa)
    if md is None:
        return "UNKNOWN", None, "数值采样失败 " + tag
    if md < 1e-4:
        return "数值一致", md, tag
    return "差异", md, tag


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--shader", default=None)
    args = ap.parse_args()

    data = json.load(open(INSN, encoding="utf-8"))
    idx = build_port_index()
    report = []
    total = {"等价": 0, "数值一致": 0, "差异": 0, "UNKNOWN": 0}

    for shader in data:
        name = shader["name"]
        if args.shader and args.shader.lower() not in name.lower():
            continue
        rows = []
        for item in shader.get("bad", []):
            status, ovar, oexpr, pvar, sim = item[0], item[1], item[2], item[3], item[4]
            if not pvar or pvar in ("", "MISS"):
                total["UNKNOWN"] += 1
                continue
            pexpr = resolve(idx, pvar) if pvar != "return" else "return"
            if pexpr == "return":
                total["UNKNOWN"] += 1
                continue
            verdict, md, note = judge(oexpr, pexpr)
            total[verdict] += 1
            rows.append((verdict, md, ovar, oexpr, pexpr, note))
        rows.sort(key=lambda r: (r[0] != "差异", -(r[1] or 0)))
        report.append((name, shader.get("n", 0), shader.get("ex", 0), shader.get("ne", 0),
                       shader.get("mi", 0), rows))


    # ---- 人工配对表: 严格判定(两侧符号同名, 没有任何猜测) ----
    curated_total = {"等价": 0, "数值一致": 0, "差异": 0, "UNKNOWN": 0}
    curated_rows = []
    if os.path.exists(PAIRS):
        try:
            pairs = json.load(open(PAIRS, encoding="utf-8"))
        except Exception:
            pairs = {}
        for shader, rows in pairs.items():
            if not isinstance(rows, list):
                continue
            for label, a, b in rows:
                verdict, md, note = judge(a, b)
                curated_total[verdict] += 1
                curated_rows.append((shader, label, verdict, md, note, a, b))
    with open(OUT_MD, "w", encoding="utf-8") as f:
        f.write("# Shader 数值等价判定（自动）\n\n")
        f.write("口径: 对 `insn_diff.json` 里已配对的语句, 两侧表达式用 sympy 解析后\n")
        f.write("先 `expand/simplify` 判严格等价, 再 %d 个随机点采样算 max|diff|;\n" % SAMPLES)
        f.write("`<1e-4` 记数值一致, 其余记差异。含贴图采样/导数/位运算的判 UNKNOWN。\n\n")
        f.write("## 汇总\n\n")
        f.write("| 结论 | 条数 |\n|---|---:|\n")
        for k, v in total.items():
            f.write("| %s | %d |\n" % (k, v))
        f.write("\n## 人工配对表（严格判定：两侧符号同名，无任何猜测）\n\n")
        f.write("| 结论 | 条数 |\n|---|---:|\n")
        for k, v in curated_total.items():
            f.write("| %s | %d |\n" % (k, v))
        f.write("\n| Shader | 表达式 | 结论 | max\\|diff\\| |\n|---|---|---|---:|\n")
        for shader, label, verdict, md, note, a, b in curated_rows:
            f.write("| %s | %s | %s | %s |\n" % (
                shader, label, verdict, ("%.4g" % md) if md is not None else "-"))
        f.write("\n## 逐 shader（自动形状配对，仅作工单线索，不作结论）\n\n")
        f.write("> 说明：原版是寄存器 SSA（`_NNN`），端口是命名局部量，两侧符号体系不同；\n")
        f.write("> 因此自动配对无法安全绑定，本表可比条数为 0，其“等价/差异”列恒为 0，不代表通过。\n\n")
        f.write("| Shader | 语句 | 1:1 | 近似 | 缺 | 等价 | 数值一致 | 差异 | UNKNOWN |\n")
        f.write("|---|---:|---:|---:|---:|---:|---:|---:|---:|\n")
        for name, n, ex, ne, mi, rows in report:
            c = {"等价": 0, "数值一致": 0, "差异": 0, "UNKNOWN": 0}
            for r in rows:
                c[r[0]] += 1
            f.write("| %s | %d | %d | %d | %d | %d | %d | %d | %d |\n" %
                    (name, n, ex, ne, mi, c["等价"], c["数值一致"], c["差异"], c["UNKNOWN"]))
        f.write("\n## 差异明细\n\n")
        anyd = False
        for name, _n, _ex, _ne, _mi, rows in report:
            ds = [r for r in rows if r[0] == "差异"]
            if not ds:
                continue
            anyd = True
            f.write("### %s\n\n" % name)
            for verdict, md, ovar, oexpr, pexpr, note in ds[:12]:
                f.write("- `%s` max|diff|=%.4g\n  - 原版: `%s`\n  - 端口: `%s`\n" %
                        (ovar, md or 0, oexpr, pexpr))
                if note:
                    f.write("  - 注: %s\n" % note)
            f.write("\n")
        if not anyd:
            f.write("无。\n")

    print(json.dumps(total, ensure_ascii=False))
    print("报告: " + OUT_MD)


if __name__ == "__main__":
    main()
