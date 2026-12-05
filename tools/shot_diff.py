#!/usr/bin/env python3
"""真机截图 vs PC 原版截图 像素级对比。

用法:
  python3 tools/shot_diff.py <ref.png> <test.png> [--out 前缀] [--crop x0,y0,x1,y1] [--gain 4]

输出:
  <前缀>_heat.png   差异热力图(越红越大)
  <前缀>_side.png   参考|测试|热图 三联
  <前缀>_stats.json 全局与 16x16 分块的统计
判定口径: 平均绝对差(0-255) / 95 分位 / 最大 / 差异像素占比(>12 灰阶)
"""
import sys, json, argparse
import numpy as np
from PIL import Image

def load(p, size=None):
    im = Image.open(p).convert('RGB')
    if size: im = im.resize(size, Image.LANCZOS)
    return np.asarray(im, dtype=np.float32)

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('ref'); ap.add_argument('test')
    ap.add_argument('--out', default='shotdiff')
    ap.add_argument('--crop', default=None, help='x0,y0,x1,y1 只比这一块(参考图坐标)')
    ap.add_argument('--gain', type=float, default=4.0)
    a = ap.parse_args()

    r = Image.open(a.ref).convert('RGB')
    t = Image.open(a.test).convert('RGB').resize(r.size, Image.LANCZOS)
    R = np.asarray(r, dtype=np.float32); T = np.asarray(t, dtype=np.float32)
    if a.crop:
        x0,y0,x1,y1 = [int(v) for v in a.crop.split(',')]
        R = R[y0:y1, x0:x1]; T = T[y0:y1, x0:x1]
    d = np.abs(R - T).max(axis=2)          # 逐像素最大通道差
    stats = dict(
        size=[int(x) for x in R.shape[1::-1]],
        mean=float(d.mean()), p95=float(np.percentile(d,95)),
        max=float(d.max()),
        over12_pct=float((d>12).mean()*100),
        over32_pct=float((d>32).mean()*100),
    )
    # 热图
    heat = np.zeros((*d.shape,3), dtype=np.float32)
    heat[...,0] = np.clip(d*a.gain, 0, 255)
    heat[...,1] = np.clip(d*a.gain*0.25, 0, 255)
    Image.fromarray(heat.astype(np.uint8)).save(a.out+'_heat.png')
    side = np.concatenate([R, np.full((R.shape[0],8,3),255,np.float32), T,
                           np.full((R.shape[0],8,3),255,np.float32), heat], axis=1)
    Image.fromarray(side.astype(np.uint8)).save(a.out+'_side.png')
    # 16x16 分块最差
    H,W = d.shape; bh,bw = H//16, W//16
    blocks=[]
    for by in range(16):
        for bx in range(16):
            blk = d[by*bh:(by+1)*bh, bx*bw:(bx+1)*bw]
            blocks.append((float(blk.mean()), bx, by))
    blocks.sort(reverse=True)
    stats['worst_blocks']=[dict(mean=round(m,1), cx=bx*W//16, cy=by*H//16, w=W//16, h=H//16) for m,bx,by in blocks[:8]]
    json.dump(stats, open(a.out+'_stats.json','w'), indent=1, ensure_ascii=False)
    print(json.dumps({k:v for k,v in stats.items() if k!='worst_blocks'}, ensure_ascii=False))
    for b in stats['worst_blocks'][:5]:
        print('  最差块 @(%d,%d) 均差 %.1f'%(b['cx'],b['cy'],b['mean']))

if __name__=='__main__': main()
