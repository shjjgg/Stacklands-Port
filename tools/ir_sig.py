#!/usr/bin/env python3
"""IR 侧签名 vs 端口源码签名 的机械对比 (不读反编译文本做人工判断, 只统计工具产物里的客观计数)。

对每个 shader 家族, 取指令数最多的 PS 变体作为"全功能变体", 统计:
  - ImageSample 次数与用到的 srv 槽
  - 运行时分支 BranchConditional 次数
  - 导数 ddx/ddy 次数
  - cbuffer 读取槽数
端口 .shader 里统计 tex2D/SAMPLE_TEXTURE2D、if、ddx/ddy、cbuffer 相关声明。
"""
import os, re, glob, json, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
IR = os.path.join(ROOT, 'shader_extract/ir_asm')
PORT = os.path.join(ROOT, 'Assets/Shaders')

KEYS = [
    ('Custom__ArrowSdfShader', 'ArrowSdfShader'),
    ('Custom__ConflictOutlineSdfShader', 'ConflictOutlineSdfShader'),
    ('Custom__ConveyorArrowShader', 'ConveyorArrowShader'),
    ('Custom__EnergyCableShader', 'EnergyCableShader'),
    ('Custom__SewerPipeShader', 'SewerPipeShader'),
    ('Custom__TransportArrowShader', 'TransportArrowShader'),
    ('Custom__TransportArrowMainlandShader', 'TransportArrowMainlandShader'),
    ('Custom__BoosterShader', 'BoosterShader'),
    ('Custom__BoosterShaderTop', 'BoosterShaderTop'),
    ('Custom__CardBackShader', 'CardBackShader'),
    ('Custom__CardShaderTest', 'CardShaderTest'),
    ('Custom__GenericCardShader', 'GenericCardShader'),
    ('Custom__StatusBar', 'StatusBar'),
    ('Custom__GridShader', 'GridShader'),
    ('Custom__FloorShader', 'FloorShader'),
    ('Custom__FloorShaderForest', 'FloorShaderForest'),
    ('Custom__FloorShaderIsland', 'FloorShaderIsland'),
    ('Custom__SpiritImageEffect', 'SpiritImageEffect'),
    ('Custom__SpiritTransitionEffect', 'SpiritTransitionEffect'),
    ('Sprites__BackgroundShader', 'Sprites-BackgroundShader'),
    ('Sprites__SpriteOnTop', 'Sprites-SpriteOnTop'),
    ('Sprites__StatusEffectSpriteShader', 'Sprites-StatusEffectSpriteShader'),
    ('Sprites__CombatCircleSpriteShader2', 'Sprites-CombatCircleSpriteShader2'),
    ('Unlit__CardopediaBackgroundShader', 'CardopediaBackgroundShader'),
    ('Transition__Cities', 'Transition-Cities'),
    ('Transition__Default', 'Transition-Default'),
    ('Transition__Energy', 'Transition-Energy'),
    ('Transition__Spirit', 'Transition-Spirit'),
]

def ir_stat(key):
    best = None
    for f in sorted(glob.glob(os.path.join(IR, key + '__*_PS.ir.txt'))):
        txt = open(f).read()
        n = txt.count(' = ')
        if best is None or n > best[0]:
            best = (n, f, txt)
    if not best:
        return None
    n, f, txt = best
    samples = re.findall(r'ImageSample %\[%(t\d)\]', txt)
    srv = sorted(set(samples))
    branches = txt.count('BranchConditional')
    deriv = len(re.findall(r'\b(DDX|DDY|DerivX|DerivY)\b', txt))
    cb = sorted(set(re.findall(r'BufferLoad %\[%(cb\d)\]', txt)))
    return dict(file=os.path.basename(f), ops=n, samples=len(samples), srv=srv,
                branches=branches, deriv=deriv, cb=cb)

def port_stat(name):
    cands = [p for p in glob.glob(os.path.join(PORT, '**/*.shader',), recursive=True)
             if os.path.basename(p)[:-7].lower() == name.lower() or
             os.path.basename(p)[:-7].lower().replace('-', '').replace('_', '') == name.lower().replace('-', '').replace('_', '')]
    if not cands:
        return None
    p = cands[0]
    txt = open(p).read()
    inc = re.findall(r'#include\s+"([^"]+)"', txt)
    body = txt
    for i in inc:
        q = os.path.normpath(os.path.join(os.path.dirname(p), i))
        if os.path.exists(q):
            body += '\n' + open(q).read()
    return dict(file=os.path.relpath(p, ROOT),
                samples=len(re.findall(r'\b(?:tex2D|SAMPLE_TEXTURE2D|tex2Dlod|SAMPLE_TEXTURE2D_LOD)\s*\(', body)),
                ifs=len(re.findall(r'\bif\s*\(', body)),
                deriv=len(re.findall(r'\b(?:ddx|ddy|fwidth|dFdx|dFdy)\s*\(', body)))

def main():
    rows = []
    for key, pname in KEYS:
        a = ir_stat(key)
        b = port_stat(pname)
        rows.append((key.replace('Custom__', '').replace('Sprites__', 'Sprites/').replace('Transition__', 'Transition/'),
                     a, b))
    w = 0
    print('%-30s %-22s %-18s %s' % ('shader', 'IR(全功能变体)', 'IR采样/分支/导数', '端口采样/if/导数'))
    for name, a, b in rows:
        if not a:
            print('%-30s %s' % (name, 'NO IR'))
            continue
        if not b:
            print('%-30s %-22s samp=%d br=%d ddx=%d  端口: 未找到源码' % (name, a['file'], a['samples'], a['branches'], a['deriv']))
            continue
        flag = ''
        if a['samples'] != b['samples']:
            flag += ' SAMP'
        if a['deriv'] and not b['deriv']:
            flag += ' DERIV'
        print('%-30s %-22s samp=%d br=%d ddx=%d  |  port samp=%d if=%d ddx=%d%s'
              % (name, a['file'], a['samples'], a['branches'], a['deriv'],
                 b['samples'], b['ifs'], b['deriv'], flag))
        w += 1
    json.dump([dict(shader=n, ir=a, port=b) for n, a, b in rows],
              open(os.path.join(ROOT, 'shader_extract/ir_sig.json'), 'w'), indent=1, ensure_ascii=False)

if __name__ == '__main__':
    main()
