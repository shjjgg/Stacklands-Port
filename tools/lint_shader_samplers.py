#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""shader 采样器声明门禁 (v1.10 新增)
来历: v1.10 构建失败 —— CardAlbedo.cginc 里新加的 tex2D(_SecondaryTex,...) 在 FORWARDADD 的
      CGPROGRAM 块里没有 sampler2D 声明, 报 undeclared identifier。Unity 每个 CGPROGRAM 块是
      独立翻译单元, 共用 cginc 也必须逐块声明。
口径: 对每个 .shader 的每个 CGPROGRAM..ENDCG 块, 收集本块 + 被 include 的 .cginc/.hlsl 里
      出现的 tex2D(_X / tex2Dlod(_X 等采样名, 与 sampler2D/tex2D _X 声明名, 差集即缺声明。
用法: python3 tools/lint_shader_samplers.py [--strict]
"""
import glob, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
USE = re.compile(r"tex(?:2D|2Dlod|2Dgrad|CUBE|2Dbias)\s*\(\s*(_\w+)")
DECL = re.compile(r"(?:sampler2D|samplerCUBE|sampler3D|sampler2DArray|Texture2D|TextureCube)\s+(_\w+)|UNITY_DECLARE_TEX2D(?:_NON_SRGB)?\s*\(\s*(_\w+)")
INC = re.compile(r'#include\s+"([^"]+)"')

def expand(path, seen=None):
    if seen is None: seen = set()
    if path in seen or not os.path.exists(path): return "", set()
    seen.add(path)
    txt = open(path, encoding="utf-8", errors="ignore").read()
    acc_use = set(USE.findall(txt))
    acc_decl = set(DECL.findall(txt))
    for inc in INC.findall(txt):
        p2 = os.path.normpath(os.path.join(os.path.dirname(path), inc))
        u2, d2 = expand(p2, seen)
        acc_use |= u2; acc_decl |= d2
    return txt, None

def block_scan(path):
    src = open(path, encoding="utf-8", errors="ignore").read()
    problems = []
    for bi, block in enumerate(re.findall(r"CGPROGRAM(.*?)ENDCG", src, re.S)):
        # 本块 include 展开
        body = block
        uses = set(USE.findall(block))
        decls = set(n for t_ in DECL.findall(block) for n in (t_ if isinstance(t_, str) else [x for x in t_ if x]))
        for inc in INC.findall(block):
            p2 = os.path.normpath(os.path.join(os.path.dirname(path), inc))
            if not os.path.exists(p2): continue
            txt = open(p2, encoding="utf-8", errors="ignore").read()
            uses |= set(USE.findall(txt))
            decls |= set(n for t_ in DECL.findall(txt) for n in (t_ if isinstance(t_, str) else [x for x in t_ if x]))
            for inc2 in INC.findall(txt):
                p3 = os.path.normpath(os.path.join(os.path.dirname(p2), inc2))
                if os.path.exists(p3):
                    t3 = open(p3, encoding="utf-8", errors="ignore").read()
                    uses |= set(USE.findall(t3)); decls |= set(n for t_ in DECL.findall(t3) for n in (t_ if isinstance(t_, str) else [x for x in t_ if x]))
        missing = uses - decls
        if missing:
            problems.append((os.path.relpath(path, ROOT), bi, sorted(missing)))
    return problems

def main():
    strict = "--strict" in sys.argv
    files = glob.glob(os.path.join(ROOT, "Assets", "Shaders", "**", "*.shader"), recursive=True)
    bad = []
    for f in sorted(files):
        for row in block_scan(f):
            bad.append(row)
    print(f"scanned={len(files)} blocks_bad={len(bad)}")
    for rel, bi, miss in bad:
        print(f"  [SAMPLER] {rel} block#{bi} 缺声明: {', '.join(miss)}")
    if strict and bad: sys.exit(1)

if __name__ == "__main__":
    main()
