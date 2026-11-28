#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""用 fxc 原始反汇编(asm_fxc/*_PS.txt) 独立复核常量, 不依赖 glsl_exact 反编译。

口径:
  - 从 asm 文本抓所有浮点立即数(含向量括号里的分量), 记多重集
  - 从端口 .shader 源码抓所有浮点字面量, 记多重集
  - 逐个 asm 常量在端口里找 |a-b| <= max(1e-4, 1e-3*|a|) 的匹配, 每个端口字面量只消费一次
  - 输出未匹配清单(即"端口确实没有这个数")
用法: python3 tools/asm_const_audit.py [--json out.json]
"""
import glob, json, math, os, re, struct, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASM = os.path.join(ROOT, 'shader_extract', 'asm_fxc')

NUM = re.compile(r'-?\d+\.\d+(?:[eE][-+]?\d+)?')
ASM_NUM = re.compile(r'(-?\d+\.\d+f?)')

# 变体分组: 同一 shader 的多个变体只统计一次(并集), 因为端口是单一实现
def shader_key(fn):
    base = os.path.basename(fn)[:-4]
    parts = base.split('__')
    if len(parts) >= 3:
        return parts[1]
    return base


def find_port_file(key):
    for d in ('Custom', 'Sprites', 'Unlit', 'Transition', 'Postprocess'):
        p = os.path.join(ROOT, 'Assets', 'Shaders', d, key + '.shader')
        if os.path.exists(p):
            return p
    for p in glob.glob(os.path.join(ROOT, 'Assets', 'Shaders', '**', key + '*.shader'), recursive=True):
        return p
    return None


def blob_floats(key):
    out = set()
    for f in glob.glob(os.path.join(ROOT, 'shader_extract', 'dxbc', '*__%s__*_PS.dxbc' % key)):
        data = open(f, 'rb').read()
        for i in range(0, len(data) - 3, 4):
            v = struct.unpack('<f', data[i:i + 4])[0]
            if not math.isfinite(v) or abs(v) < 1e-4 or abs(v) > 1e6:
                continue
            if abs(v - round(v)) < 1e-9 and abs(v) <= 4096:
                continue
            out.add(round(v, 6))
    return out


def asm_floats(path):
    txt = open(path, encoding='utf-8', errors='ignore').read()
    vals = []
    for m in ASM_NUM.finditer(txt):
        s = m.group(1).rstrip('f')
        try:
            v = float(s)
        except ValueError:
            continue
        vals.append(v)
    return vals


def port_floats(path, seen=None):
    if seen is None:
        seen = set()
    if path in seen:
        return []
    seen.add(path)
    txt = open(path, encoding='utf-8', errors='ignore').read()
    vals = []
    for m in NUM.finditer(txt):
        try:
            v = float(m.group(0))
        except ValueError:
            continue
        vals.append(v)
        vals.append(-v)   # 源码里 a - 0.085 的字面量与 asm 的 -0.085 等价, 符号不作证据
    # 跟随 #include "..", 把 Common/*.cginc 的常量一起算进来
    for inc in re.findall(r'#include\s+"([^"]+\.cginc)"', txt):
        base = os.path.dirname(path)
        ipath = os.path.normpath(os.path.join(base, inc))
        if os.path.exists(ipath):
            vals.extend(port_floats(ipath, seen))
        else:
            for r in glob.glob(os.path.join(ROOT, 'Assets', 'Shaders', '**', os.path.basename(inc)), recursive=True):
                vals.extend(port_floats(r, seen))
                break
    return vals


def match(a, plist, used):
    tol = max(1e-4, 1e-3 * abs(a))
    for i, p in enumerate(plist):
        if i in used:
            continue
        if abs(p - a) <= tol:
            used.add(i)
            return True
    return False


def main():
    groups = {}
    for f in sorted(glob.glob(os.path.join(ASM, '*_PS.txt'))):
        groups.setdefault(shader_key(f), []).append(f)

    report = {}
    for key, files in sorted(groups.items()):
        port = find_port_file(key)
        all_asm = []
        for f in files:
            all_asm.extend(asm_floats(f))
        uniq = sorted(set(round(v, 6) for v in all_asm))
        if not port:
            report[key] = {'port': None, 'asm_consts': len(uniq), 'missing': []}
            continue
        pf = port_floats(port)
        used = set()
        missing = []
        for v in uniq:
            if not match(v, pf, used):
                missing.append(v)
        blob = blob_floats(key)
        confirmed = [v for v in missing if any(abs(v - b) <= max(1e-4, 1e-3 * abs(v)) for b in blob)]
        report[key] = {
            'port': os.path.relpath(port, ROOT),
            'blob_confirmed': confirmed,
            'variants': len(files),
            'asm_consts': len(uniq),
            'missing': missing,
        }

    total = sum(len(v['missing']) for v in report.values())
    for k, v in report.items():
        ms = ' '.join(('%g' % x) for x in v['missing']) if v['missing'] else '-'
        bc = v.get('blob_confirmed') or []
        bs = ('  字节实证:' + ' '.join('%g' % x for x in bc)) if bc else ''
        print('%-28s asm=%3d miss=%2d  %s%s' % (k, v['asm_consts'], len(v['missing']), ms, bs))
    print('总: %d 支, 未匹配常量 %d 个' % (len(report), total))

    if '--json' in sys.argv:
        out = sys.argv[sys.argv.index('--json') + 1]
        json.dump(report, open(out, 'w'), indent=1, ensure_ascii=False)
        print('写出', out)


if __name__ == '__main__':
    main()
