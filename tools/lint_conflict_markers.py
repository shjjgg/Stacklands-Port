#!/usr/bin/env python3
"""拦截"把 git 冲突标记提交上去"这类事故(2026-12-12 真发生过一次, 且已 push 到 main)。
只扫会被编译/执行/阅读的文本文件, 跳过二进制与 .git。
用法: python3 tools/lint_conflict_markers.py [--root .]
"""
import argparse, os, sys

BAD = ('<<<<<<< ', '>>>>>>> ')
SKIP_DIRS = {'.git', 'Library', 'Temp', 'Obj', 'Build', 'Builds', 'builds', 'shader_extract',
             'node_modules', '.dl', 'decompiled', 'Decompiled'}
EXTS = {'.cs', '.shader', '.cginc', '.hlsl', '.glsl', '.frag', '.py', '.md', '.yml', '.yaml',
        '.json', '.txt', '.sh', '.xml', '.gradle', '.properties'}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--root', default='.')
    a = ap.parse_args()
    hits = []
    for dirpath, dirnames, filenames in os.walk(a.root):
        dirnames[:] = [d for d in dirnames if d not in SKIP_DIRS]
        for fn in filenames:
            if os.path.splitext(fn)[1].lower() not in EXTS:
                continue
            p = os.path.join(dirpath, fn)
            try:
                with open(p, encoding='utf-8', errors='strict') as f:
                    for i, line in enumerate(f, 1):
                        if line.startswith(BAD):
                            hits.append((p, i, line.strip()[:60]))
            except (UnicodeDecodeError, OSError):
                continue
    for p, i, s in hits:
        print('::error::%s:%d 冲突标记: %s' % (p, i, s))
    print('conflict markers=%d' % len(hits))
    return 1 if hits else 0


if __name__ == '__main__':
    sys.exit(main())
