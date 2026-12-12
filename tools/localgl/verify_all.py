#!/usr/bin/env python3
"""一键对照: 原版 GLSL(glsl_exact) vs 端口实现(GLSL 镜像), 逐像素 diff。
用法: python3 tools/localgl/verify_all.py [--size 384]
"""
import subprocess, sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cases import CASES

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
R = 'python3 tools/localgl/render.py'
D = 'python3 tools/shot_diff.py'
S = int(sys.argv[sys.argv.index('--size')+1]) if '--size' in sys.argv else 384

def run(cmd):
    subprocess.run(cmd, shell=True, cwd=ROOT, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

rows = []
for c in CASES:
    a = '/tmp/va_ref.png'; b = '/tmp/va_por.png'
    # 镜像缺失(历史上手工生成在 /tmp, 非持久)时跳过而不是整表崩掉
    _missing = [x for x in (c['ref'], c['por']) if not os.path.exists(os.path.join(ROOT, x))]
    if _missing:
        print('SKIP %-32s 缺文件: %s' % (c['name'], ', '.join(_missing)))
        continue
    tex = f" --tex {c['tex']}" if c.get('tex') else ''
    pl = f" --plane {c['plane']}" if c.get('plane') else ''
    wp = f" --wpname {c['wp']}" if c.get('wp') else ''
    ov = f" --override \"{c['ref_ov']}\"" if c.get('ref_ov') else ''
    pov = f" --override \"{c['por_ov']}\"" if c.get('por_ov') else ''
    run(f"{R} {c['ref']} {a} --size {S}{tex}{pl}{wp}{ov} " + ' '.join(f'--set {s}' for s in c['ref_set']))
    run(f"{R} {c['por']} {b} --size {S}{tex}{pl}{wp}{pov} " + ' '.join(f'--set {s}' for s in c['por_set']))
    out = subprocess.run(f"{D} {a} {b} --out /tmp/va_diff", shell=True, cwd=ROOT, capture_output=True, text=True).stdout
    j = json.loads(out.split('\n')[0])
    rows.append((c['name'], j['mean'], j['p95'], j['max'], j['over12_pct']))

print('%-26s %8s %8s %6s %8s' % ('对照项', '均值差', 'p95', '最大', '>12占比%'))
for n, m, p, mx, pct in rows:
    print('%-26s %8.2f %8.0f %6.0f %8.2f' % (n, m, p, mx, pct))

# 退化像素/已知 tie 的说明: 表里数字照实打印, 备注单独一行, 免得被当成"又坏了"
for c in CASES:
    if c.get('note'):
        print('  备注 %-26s %s' % (c['name'], c['note']))
