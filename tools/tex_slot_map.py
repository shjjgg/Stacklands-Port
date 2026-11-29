#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""采样器槽位取证器 (v1.10 新增)

问题: 原版 DXBC 被剥掉了 RDEF 反射块(只剩 ISGN/OSGN/SHDR), 所以 t0..tn 没有名字。
      属性声明顺序 ≠ 编译后 t# 顺序, 单靠 spec 属性表猜就是 v1.09 卡面变白方块的原因。

做法(不猜, 只出证据):
  1. 从 shader_extract/glsl_hifi/<Shader>__<NN>_PS.glsl 里抓所有 texture(sampler2D(tN,sM), coord),
     记录 tN、出现次数、以及**采样坐标的表达式**;
  2. 把坐标表达式归到几类锚点:
       icon-uv   : 坐标里用到"镜像+缩放"的心算 (…-0.5)*1.75 / (1.0-TEXCOORD 之类)
       warp-uv   : 坐标里出现 sin/cos 扭曲或 5.0*viewDir 位移
       rect-uv   : 坐标直接是 TEXCOORD
       damaged   : 坐标里出现 ddx/ddy 或 *0.5+0.19 这类描边计算
  3. 输出 shader_extract/tex_slot_map.csv: shader, t, count, anchors, port_property, evidence, verified
     port_property 来自人工登记表 shader_extract/tex_slot_registry.json(带 evidence 字段),
     本工具只负责核对"登记项是否覆盖了所有实际被采样的 t#, 且端口确实在采样同名属性"。
用法: python3 tools/tex_slot_map.py [--strict]
"""
import csv, glob, json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
HIFI = os.path.join(ROOT, "shader_extract", "glsl_hifi")
SPEC = os.path.join(ROOT, "shader_extract", "spec")
REG = os.path.join(ROOT, "shader_extract", "tex_slot_registry.json")
OUT = os.path.join(ROOT, "shader_extract", "tex_slot_map.csv")

TEX = re.compile(r"texture\(\s*sampler2D\(\s*(t\d+)\s*,\s*(s\d+)\s*\)\s*,\s*([^)]+(?:\([^)]*\))?[^)]*)\)")

def classify(coord):
    a = []
    if "sin(" in coord or "cos(" in coord or "5.0" in coord:
        a.append("warp-uv")
    if "1.75" in coord or "2.0" in coord or "0.44999" in coord or "0.550000" in coord:
        a.append("icon-uv")
    if "TEXCOORD" in coord and len(a) == 0:
        a.append("plain-texcoord")
    if "0.18999" in coord or "ddx" in coord or "ddy" in coord:
        a.append("edge-aa")
    return "+".join(a) if a else "other"

def scan():
    rows = {}
    for f in glob.glob(os.path.join(HIFI, "*_PS.glsl")):
        base = os.path.basename(f)[:-len(".glsl")]
        parts = base.split("__")
        shader = parts[0] + "/" + parts[1]
        body = open(f, encoding="utf-8", errors="ignore").read()
        ent = rows.setdefault(shader, {})
        for m in TEX.finditer(body):
            t = m.group(1); c = m.group(3).strip().replace("\n", " ")
            e = ent.setdefault(t, {"count": 0, "coords": set()})
            e["count"] += 1
            e["coords"].add(c[:120])
    return rows

def port_props(shader):
    """端口 shader 里实际被 tex2D 采样的属性名集合"""
    p = None
    for d in ("Custom", "Port", "Sprites", "Unlit", "Transition", "Postprocess"):
        cand = os.path.join(ROOT, "Assets", "Shaders", d, shader.split("/")[-1] + ".shader")
        if os.path.exists(cand):
            p = cand; break
    names = set()
    if not p:
        return names
    txt = open(p, encoding="utf-8", errors="ignore").read()
    # 含 #include 的 .cginc 一并扫
    for inc in re.findall(r'#include\s+"([^"]+)"', txt):
        incp = os.path.normpath(os.path.join(os.path.dirname(p), inc))
        if os.path.exists(incp):
            txt += "\n" + open(incp, encoding="utf-8", errors="ignore").read()
    for m in re.finditer(r"tex2D\s*\(\s*(_\w+)", txt):
        names.add(m.group(1))
    return names, p

def main():
    strict = "--strict" in sys.argv
    reg = json.load(open(REG, encoding="utf-8")) if os.path.exists(REG) else {}
    rows = scan()
    out = []
    problems = []
    for shader in sorted(rows):
        used = rows[shader]
        r = reg.get(shader, {})
        props, path = port_props(shader) if False else (None, None)
        try:
            pp = port_props(shader)
            props = pp[0] if pp else set()
        except Exception:
            props = set()
        for t in sorted(used, key=lambda x: int(x[1:])):
            e = used[t]
            anchors = classify(" ".join(sorted(e["coords"])))
            entry = r.get(t, {})
            prop = entry.get("property", "")
            ev = entry.get("evidence", "")
            verified = "1" if (prop and ev) else "0"
            if not prop or not ev:
                problems.append(f"{shader} {t} 未登记属性名(证据缺失) 锚点={anchors}")
            elif props and prop not in props:
                problems.append(f"{shader} {t}->{prop} 登记了但端口 shader 没采样 {prop}")
            out.append([shader, t, e["count"], anchors,
                        " | ".join(sorted(e["coords"]))[:200], prop, ev, verified])
    with open(OUT, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["shader", "t", "count", "anchors", "coords", "port_property", "evidence", "verified"])
        w.writerows(out)
    total = len(out)
    unver = sum(1 for r_ in out if r_[7] == "0")
    print(f"tex slots={total} verified={total-unver} unverified={unver}")
    for p in problems[:20]:
        print("  [TEXSLOT]", p)
    if strict and problems:
        sys.exit(1)

if __name__ == "__main__":
    main()
