#!/usr/bin/env python3
"""生成 verify_all 用的确定性测试贴图(此前手工放在 /tmp, 不持久)。
用法: python3 tools/localgl/gen_test_textures.py
产出: tools/localgl/assets/{white,grad,stripe}.png
"""
import os
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, 'tools/localgl/assets')
os.makedirs(OUT, exist_ok=True)
N = 64

white = Image.new('RGBA', (N, N), (255, 255, 255, 255))
white.save(os.path.join(OUT, 'white.png'))

grad = Image.new('RGBA', (N, N))
for y in range(N):
    for x in range(N):
        v = int(255 * x / (N - 1))
        grad.putpixel((x, y), (v, v, v, 255))
grad.save(os.path.join(OUT, 'grad.png'))

stripe = Image.new('RGBA', (N, N))
for y in range(N):
    for x in range(N):
        v = 255 if (x // 8) % 2 == 0 else 0
        stripe.putpixel((x, y), (v, v, v, 255))
stripe.save(os.path.join(OUT, 'stripe.png'))
print('wrote white/grad/stripe ->', OUT)
