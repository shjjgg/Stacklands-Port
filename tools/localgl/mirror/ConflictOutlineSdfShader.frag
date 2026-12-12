#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
// ConflictOutlineSdfShader FORWARDBASE 尾段对照: 输出 _211.._213
uniform vec4 _Color; uniform vec4 _OutlineColor;
uniform vec4 _Size; uniform float _OutlineThickness; uniform vec4 _Time;
uniform vec3 _ObjPos;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 vWorldPos;
layout(location = 0) out vec4 SV_Target;

float FSin(float x){ return fract(sin(roundEven(x)) * 43758.546875) - 0.5; }

vec3 frag(vec2 uv, vec3 wp)
{
    float wx = wp.x, wz = wp.z;
    float h1 = FSin(wx * 800.0);
    float z1 = wz + h1 * 0.007;
    float h2 = FSin(z1 * 400.0);
    float h3 = FSin((roundEven(z1 * 10.0) + _Time.y) * 200.0);
    float x1 = wx + h2 * 0.007 + h3 * 0.01;
    float h4 = FSin((roundEven(x1 * 10.0) + _Time.y) * 200.0);
    float z2 = z1 + h4 * 0.01;

    vec2 q = max(abs(vec2(x1, z2) - _ObjPos.xz) - _Size.xy * 0.5, 0.0);
    float d = length(q);
    float aa = abs(dFdy(d)) + abs(dFdx(d));
    float cov1 = clamp01((d - (_OutlineThickness - aa * 0.5)) / max(aa, 1e-9));
    vec3 col = mix(_Color.rgb, _OutlineColor.rgb, cov1);
    float r2 = _OutlineThickness * 2.0;
    float cov2 = clamp01((d - (r2 - aa * 0.5)) / max(aa, 1e-9));
    return col * (1.0 - cov2);
}
void main(){ SV_Target = vec4(frag(vUv, vWorldPos), 1.0); }
