#!/usr/bin/env python3
"""把端口自己的 HLSL 片段(Unity cginc 里的函数体)机械翻成 GLSL，用于本地数值对照。
只覆盖我们自研 shader 用到的子集：向量类型、lerp/saturate/frac、tex2D、ddx/ddy。
"""
import re, sys

def convert(src):
    s = src
    s = re.sub(r'^\s*#include[^\n]*\n', '', s, flags=re.M)
    s = re.sub(r'^\s*//[^\n]*\n', '', s, flags=re.M)
    s = s.replace('float2x2', 'mat2').replace('float3x3', 'mat3').replace('float4x4', 'mat4')
    s = re.sub(r'\bfloat(\d)\b', r'vec\1', s)
    s = re.sub(r'\buint(\d)\b', r'uvec\1', s)
    s = s.replace('saturate(', 'clamp01(')
    s = re.sub(r'\blerp\(', 'mix(', s)
    s = re.sub(r'\bfrac\(', 'fract(', s)
    s = re.sub(r'\btex2D\(', 'texture(', s)
    s = re.sub(r'\.\s*texture\(', '.', s)          # 我们去掉了 sampler 的 .texture 调用
    # rsqrt(x) 在 GLSL 里没有对应内建(以前漏译, 会留下未初始化变量), 展开成 1.0/sqrt(x)
    s = re.sub(r'\brsqrt\((.*?)\)', r'(1.0/sqrt(\1))', s)
    s = re.sub(r'\bddx\(', 'dFdx(', s)
    s = re.sub(r'\bddy\(', 'dFdy(', s)
    # HLSL round() 语义是 round-to-nearest-even(D3D/SPIR-V 都是 roundEven);
    # GLSL 的 round() 是半数远离零, 直译会在 hash 的 sin(round(x*150)) 上产生零星大差
    s = re.sub(r'\bround\(', 'roundEven(', s)
    s = re.sub(r'\bstatic\b', '', s)
    s = re.sub(r'\bUNITY_\w+\([^)]*\)\s*;', '', s)
    return s

HEADER = '''#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
#define half float
#define half2 vec2
#define half3 vec3
#define half4 vec4
'''

if __name__ == '__main__':
    src = open(sys.argv[1], encoding='utf-8').read()
    out = HEADER + convert(src)
    open(sys.argv[2], 'w').write(out)
    print('wrote', sys.argv[2])
