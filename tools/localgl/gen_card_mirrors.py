#!/usr/bin/env python3
"""从 Assets/Shaders/Common/CardAlbedo.cginc 生成卡面对照镜像(此前手工放 /tmp, 已丢失)。
产出:
  tools/localgl/mirror/card_albedo.frag  —— 返回 albedo(与 OriginalPS 的 _486.._488 对应)
  tools/localgl/mirror/card_frame.frag   —— 返回内框权重 frame(与原版 _435 对应)
改 CardAlbedo.cginc 后必须重跑, 否则 verify_all 用旧镜像。
用法: python3 tools/localgl/gen_card_mirrors.py
"""
import os, re, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from hlsl2glsl import convert, HEADER

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CGINC = os.path.join(ROOT, 'Assets/Shaders/Common/CardAlbedo.cginc')
OUT = os.path.join(ROOT, 'tools/localgl/mirror')

UNIFORMS = '''
uniform vec4 _Color; uniform vec4 _Color2; uniform vec4 _IconColor; uniform vec4 _BorderColor;
uniform vec4 _IconUV; uniform vec4 _Time; uniform vec3 _WorldSpaceCameraPos;
uniform float _Foil; uniform float _Damaged; uniform float _ShineStrength; uniform float _SparkleIntensity;
uniform float _HasSecondaryIcon; uniform float _IsChest; uniform float _HasOutputDir; uniform float _FlipIcon;
uniform sampler2D _MainTex; uniform sampler2D _IconTex; uniform sampler2D _SecondaryTex;
uniform sampler2D _RainbowTex; uniform sampler2D _DamagedTex;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 0) out vec4 SV_Target;
'''

def body_of(src):
    i0 = src.index('float3 CardAlbedo(float2 uv, float3 worldPos)')
    i0 = src.index('{', i0) + 1
    # 函数体到文件末尾的最后一个 '}' 之前
    i1 = src.rindex('}')
    return src[i0:i1]

body = body_of(open(CGINC, encoding='utf-8').read())
body = body.replace('normalize(UnityWorldSpaceViewDir(worldPos))', 'normalize(_WorldSpaceCameraPos - worldPos)')
g = convert(body)
g = g.replace('return albedo;', '')   # 末尾的 return 由模板提供
g = re.sub(r'\buv\b', 'vUv', g)
g = re.sub(r'\bworldPos\b', 'vWp', g)

tmpl = (HEADER + UNIFORMS + '''
vec3 frag(vec2 vUv, vec3 vWp){
%s
return %s;
}
void main(){ SV_Target = vec4(frag(vUv, vec3(0.0, 0.0, 1.0)), 1.0); }
''')

os.makedirs(OUT, exist_ok=True)
for name, ret in (('card_albedo.frag', 'albedo'), ('card_frame.frag', 'vec3(frame)')):
    open(os.path.join(OUT, name), 'w', encoding='utf-8').write(tmpl % (g, ret))
    print('生成', name)
