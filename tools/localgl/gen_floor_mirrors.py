#!/usr/bin/env python3
"""从 Assets/Shaders/Custom/Floor*.shader 的 FORWARDBASE frag 直接生成 GLSL 镜像。
改 shader 后必须重跑本脚本，否则 verify_all 用的是旧镜像。
用法: python3 tools/localgl/gen_floor_mirrors.py
"""
import os, re, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from hlsl2glsl import convert

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DECL = '''#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
#define half float
#define half2 vec2
#define half3 vec3
#define half4 vec4
'''
SPECS = [
  # shader 文件, 镜像名, uniform 头, 额外替换
  ('FloorShader', 'FloorShader.frag',
   '''uniform float _WorldSizeIncrease; uniform vec4 _Color; uniform vec4 _Color2;
uniform sampler2D _OffsetTex; uniform vec4 _StoneColor; uniform vec4 _StoneEdge;
uniform vec4 _EdgeColor; uniform float _EdgeThickness; uniform sampler2D _MainTex;
uniform float _Glossiness; uniform float _Metallic; uniform vec4 _Rect;''', 'vWorldPos'),
  ('FloorShaderForest', 'FloorShaderForest.frag',
   '''uniform float _WorldSizeIncrease; uniform vec4 _Color; uniform vec4 _Color2;
uniform vec4 _EdgeColor; uniform float _EdgeThickness; uniform vec4 _Rect;
uniform sampler2D _OffsetTex;''', 'vWp'),
  ('FloorShaderIsland', 'FloorShaderIsland.frag',
   '''uniform vec4 _Rect; uniform float _IslandDownsize;
uniform vec4 _WaterColor; uniform vec4 _FaceColor; uniform vec4 _EdgeColor; uniform vec4 _OutlineColor;
uniform float _EdgeThickness; uniform sampler2D _SdfTex; uniform vec4 _Time;''', 'vWp'),
]

def body_of(src):
    i0 = src.index('float4 frag(v2f i) : SV_Target')
    i1 = src.index('return col;', i0)
    b = src[i0:i1]
    return b[b.index('{') + 1:]

for shader, out, uniforms, wp in SPECS:
    src = open(os.path.join(ROOT, 'Assets/Shaders/Custom/%s.shader' % shader), encoding='utf-8').read()
    body = body_of(src)
    body = '\n'.join(l for l in body.split('\n')
                     if 'SokpopShade' not in l and 'col.a' not in l and 'discard' not in l)
    body = body.replace('i.worldPos', wp).replace('i.uv', 'vUv').replace('i.color.rgb', 'vec3(1.0)')
    body = body.replace('mul(unity_ObjectToWorld, float4(0,0,0,1))', 'float4(0,0,0,1)')
    head = DECL + uniforms + '''
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 %s;
layout(location = 0) out vec4 SV_Target;
float Hash01(float x){ return fract(sin(round(x))*43758.546875)-0.5; }
''' % wp
    g = convert(body)
    txt = head + 'vec3 frag(vec2 vUv, vec3 %s){\n%s\nreturn albedo;\n}\nvoid main(){ SV_Target = vec4(frag(vUv, %s),1.0); }\n' % (wp, g, wp)
    open(os.path.join(ROOT, 'tools/localgl/mirror', out), 'w', encoding='utf-8').write(txt)
    print('生成', out)
