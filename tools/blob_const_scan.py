#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""第三源: 完全不经过任何反编译器, 直接扫 DXBC 二进制里的 IEEE-754 立即数。

理由: asm_fxc/*.txt 与 tools/bin/dxbc_disasm 是同一个工具产出, glsl_exact 是
DXBC→SPIR-V→GLSL 的另一条管道, 两者都可能错。立即数常量在 SM4/SM5 指令流里就是
按 32 位 float 原样存放的, 因此可以绕过两条管道直接从字节里取证。

口径: 每个 DXBC 按 4 字节窗口解 float, 过滤 NaN/Inf/次正规数与离谱量级,
按 6 位有效数字去重后输出。它只能证"字节里有这个数"(存在性), 不能证明它被
哪条指令用到 —— 用作对照第三方证据, 不作为唯一依据。

用法: python3 tools/blob_const_scan.py Custom__GenericCardShader__16_PS
      python3 tools/blob_const_scan.py --all
"""
import glob, math, os, struct, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DXBC = os.path.join(ROOT, 'shader_extract', 'dxbc')


def floats_in(path):
    data = open(path, 'rb').read()
    out = set()
    for i in range(0, len(data) - 3, 4):
        v = struct.unpack('<f', data[i:i + 4])[0]
        if not math.isfinite(v):
            continue
        a = abs(v)
        if a < 1e-4 or a > 1e6:
            continue
        # 排除整数: 整数常量(0/1/2…)更可能是操作数位域, 不是 float 立即数
        if abs(v - round(v)) < 1e-9 and a <= 4096:
            continue
        out.add(round(v, 6))
    return out


def find(key):
    for p in glob.glob(os.path.join(DXBC, key + '*.dxbc')):
        return p
    return None


def main():
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    if '--all' in sys.argv:
        files = sorted(glob.glob(os.path.join(DXBC, '*_PS.dxbc')))
    else:
        files = [find(a) for a in args]
        files = [f for f in files if f]
    if not files:
        print('用法: blob_const_scan.py <key> | --all')
        return
    for f in files:
        vals = floats_in(f)
        name = os.path.basename(f)[:-5]
        s = ' '.join('%g' % v for v in sorted(vals))
        print('%s  n=%d' % (name, len(vals)))
        print('   ' + s)


if __name__ == '__main__':
    main()
