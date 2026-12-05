#!/usr/bin/env python3
"""Vulkan 风格 GLSL (glsl_exact) → GL 4.5 core GLSL。

 1. 去 GL_EXT_* 扩展、#version 450 → core
 2. std140 块去 set=/binding=
 3. 删掉分离式 sampler / texture2D / texture3D / textureCube 声明
 4. sampler2D(tN, sM) → 独立 sampler2D u_tN_sM
 5. spvNMin/Max/Clamp → min/max/clamp；demote → discard
"""
import re, sys

def convert(src):
    s = re.sub(r'#version 450(?! core)', '#version 450 core', src)
    s = re.sub(r'#extension GL_EXT_\w+ : (require|enable)\n', '', s)
    s = re.sub(r'layout\(set = \d+, binding = \d+, std140\)', 'layout(std140)', s)
    # GridShader 等用 scalar 布局块; 我们的对照只需要按名写成员, 换成 std140 让 render.py 的偏移自算生效
    s = re.sub(r'layout\(set = \d+, binding = \d+, scalar\)', 'layout(std140)', s)
    # 分离式采样器/纹理声明：整行删除
    s = '\n'.join(l for l in s.split('\n')
                  if not re.match(r'\s*(layout\(set[^)]*\)\s*)?uniform\s+(sampler|texture2D|texture3D|textureCube|texture2DArray)\s+(s\d+|t\d+)\s*;', l))
    s = '\n'.join(l for l in s.split('\n') if 'spirv_instruction(' not in l)
    s = s.replace('spvNMin', 'min').replace('spvNMax', 'max').replace('spvNClamp', 'clamp')
    s = re.sub(r'\bdemote\s*;', 'discard;', s)
    combos = sorted(set(re.findall(r'sampler(2D|3D|Cube)\((t\d+),\s*(s\d+)\)', s)))
    for dim, tex, smp in combos:
        s = re.sub('sampler%s\\(%s,\\s*%s\\)' % (dim, tex, smp), 'u_%s_%s' % (tex, smp), s)
    decl = ''.join('uniform sampler%s u_%s_%s;\n' % (d, t, m) for d, t, m in combos)
    i = s.find('layout(std140)')
    if i >= 0:
        s = s[:i] + decl + '\n' + s[i:]
    elif decl:
        s = s.replace('void main', decl + '\nvoid main', 1)
    return s

if __name__ == '__main__':
    open(sys.argv[2], 'w').write(convert(open(sys.argv[1], encoding='utf-8').read()))
    print('wrote', sys.argv[2])
