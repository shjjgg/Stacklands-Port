#!/usr/bin/env python3
"""拦住"运行时脚本"里必编译不过的名字歧义 (v1.08 起)。

起因: PortRenderAudit.cs 同时 `using System;` 与 `using UnityEngine;`,
写了裸 `Object.FindObjectsOfType<T>()` → CS0104(Object 同时匹配 System.Object 与 UnityEngine.Object),
本地没编译器, 一路跑到 GameCI 才炸, 白耗一趟 30 分钟构建。

规则(只报"同时导入 System 与 UnityEngine 的文件里出现裸 Object."):
  - 裸 `Object.` / `Object<` / `new Object(` 视为歧义, 要求写 `UnityEngine.Object`。
  - 注释、字符串字面量里的内容先抹掉再判。

用法: python3 tools/lint_cs_ambiguity.py [--dir Assets/Scripts]
"""
from __future__ import annotations
import argparse, re, sys
from pathlib import Path

COMMENT_OR_STR = re.compile(r'//[^\n]*|/\*.*?\*/|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'', re.S)
BARE_OBJECT = re.compile(r'(?<![\w.])Object\s*(?:\.|<|\()')


def strip_noise(code: str) -> str:
    return COMMENT_OR_STR.sub(' ', code)


def scan(path: Path) -> list[str]:
    raw = path.read_text(encoding="utf-8", errors="replace")
    has_system = re.search(r'^\s*using\s+System\s*;', raw, re.M)
    has_unity = re.search(r'^\s*using\s+UnityEngine\s*;', raw, re.M)
    if not (has_system and has_unity):
        return []
    code = strip_noise(raw)
    out = []
    for i, line in enumerate(code.split('\n'), 1):
        if BARE_OBJECT.search(line):
            out.append(f"{path}:{i}: 裸 Object.* 与 using System 冲突 → 改 UnityEngine.Object: {line.strip()[:90]}")
    return out


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--dir", default="Assets/Scripts")
    ap.add_argument("--warn-only", action="store_true", help="只打印, 不返回非零(可接进 CI 观察期)")
    a = ap.parse_args()
    files = sorted(Path(a.dir).rglob("*.cs"))
    issues = []
    for f in files:
        issues += scan(f)
    for s in issues:
        print("[AMBIG] " + s)
    print(f"scanned={len(files)} issues={len(issues)}")
    return 0 if (a.warn_only or not issues) else 1


if __name__ == "__main__":
    sys.exit(main())
