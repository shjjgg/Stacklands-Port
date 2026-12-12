#!/usr/bin/env python3
"""把单个对照用例的差异定位到像素坐标(排查残差用)。
用法: python3 tools/localgl/probe_case.py "StatusBar" [--size 384] [--top 12]
"""
import os, subprocess, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cases import CASES

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
R = 'python3 tools/localgl/render.py'
S = int(sys.argv[sys.argv.index('--size')+1]) if '--size' in sys.argv else 384
TOP = int(sys.argv[sys.argv.index('--top')+1]) if '--top' in sys.argv else 12
name = sys.argv[1]
c = next(x for x in CASES if x['name'] == name)

def run(cmd):
    subprocess.run(cmd, shell=True, cwd=ROOT, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

tex = f" --tex {c['tex']}" if c.get('tex') else ''
pl = f" --plane {c['plane']}" if c.get('plane') else ''
wp = f" --wpname {c['wp']}" if c.get('wp') else ''
ov = f" --override \"{c['ref_ov']}\"" if c.get('ref_ov') else ''
pov = f" --override \"{c['por_ov']}\"" if c.get('por_ov') else ''
a, b = '/tmp/pc_ref.png', '/tmp/pc_por.png'
run(f"{R} {c['ref']} {a} --size {S}{tex}{pl}{wp}{ov} " + ' '.join(f'--set {s}' for s in c['ref_set']))
run(f"{R} {c['por']} {b} --size {S}{tex}{pl}{wp}{pov} " + ' '.join(f'--set {s}' for s in c['por_set']))
A = np.asarray(Image.open(a).convert('RGB'), np.float32)
B = np.asarray(Image.open(b).convert('RGB'), np.float32)
d = np.abs(A - B).max(axis=2)
ys, xs = np.nonzero(d > 12)
print('%s: size=%dx%d mean=%.3f max=%.0f pixels>12=%d (%.2f%%)'
      % (name, A.shape[1], A.shape[0], d.mean(), d.max(), len(ys), 100.0 * len(ys) / d.size))
if len(ys):
    print('  bbox x[%d..%d] y[%d..%d]' % (xs.min(), xs.max(), ys.min(), ys.max()))
    print('  unique rows=%d cols=%d' % (len(set(ys.tolist())), len(set(xs.tolist()))))
    order = np.argsort(-d[ys, xs])[:TOP]
    for k in order:
        y, x = ys[k], xs[k]
        print('   (%4d,%4d) d=%5.0f ref=%s por=%s' % (x, y, d[y, x],
              A[y, x].astype(int).tolist(), B[y, x].astype(int).tolist()))
Image.fromarray(np.clip(np.stack([d * 4, d, d * 0.25], -1), 0, 255).astype(np.uint8)).save('/tmp/pc_heat.png')
