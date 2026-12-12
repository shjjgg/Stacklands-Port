#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
// SewerPipeShader FORWARDBASE 尾段对照: 输出 _290.._292 (albedo rgb)
uniform vec4 _Color; uniform vec4 _OutlineColor; uniform vec4 _ThickColor;
uniform vec4 _Start; uniform vec4 _End;
uniform float _LineThickness; uniform float _OutlineThickness;
uniform float _Noise; uniform float _HighlightAmount; uniform float _BaseAlpha;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 vWorldPos;
layout(location = 0) out vec4 SV_Target;

float FSin(float x){ return fract(sin(roundEven(x)) * 43758.546875) - 0.5; }

vec2 Jitter(float wx, float wz, float noise)
{
    float h1 = FSin(wx * 1000.0);
    float z1 = wz + h1 * noise * 0.005;
    float h2 = FSin(z1 * 500.0);
    return vec2(wx + h2 * noise * 0.005, z1);
}

float Band(float d, float r, float aa){ return clamp01((d - (r - aa * 0.5)) / max(aa, 1e-9)); }

void SewerD(vec2 p, vec2 s, vec2 e, out float dd, out float arc)
{
    vec2 mid = (s + e) * 0.5;
    float best = 100000.0; float acc = 0.0;
    for (int i = 0; i < 3; i++)
    {
        vec2 a = (i == 0) ? s : mid;
        vec2 b = ((i + 1) >= 1 && (i + 1) < 3) ? mid : e;
        if (i == 0) b = mid;
        vec2 seg = b - a; vec2 rel = p - a;
        float l2 = dot(seg, seg);
        float sl = clamp01(dot(rel, seg) / max(l2, 1e-12));
        vec2 res = rel - seg * sl;
        float len = sqrt(max(l2, 1e-12));
        float sd = sqrt(dot(res, res)) * ((dot(vec2(seg.y, -seg.x), rel) > 0.0) ? 1.0 : -1.0);
        if (abs(sd) < abs(best)) { best = sd; arc = sl * len + acc; }
        acc += len;
    }
    dd = best; arc = arc;
}

vec3 frag(vec2 uv, vec3 wp)
{
    vec2 p = Jitter(wp.x, wp.z, _Noise);
    float d, arc;
    SewerD(p, _Start.xy, _End.xy, d, arc);

    float a  = abs(d);
    float aa = abs(dFdx(a)) + abs(dFdy(a));
    bool groove = fract(arc * 3.5) > 0.8;
    float dS = groove ? a * 0.8 : a;
    float r1 = _OutlineThickness + _LineThickness;
    float cov1 = Band(dS, r1, aa);

    vec3 base = groove ? _ThickColor.rgb : _Color.rgb;
    float dd = -d;
    bool edge = (groove && (dd < r1 * 1.1 && r1 * 0.5 < dd))
             || ((r1 * 0.3 < dd && dd < r1 * 0.8) && !groove);
    vec3 lit = edge ? base * _HighlightAmount : base;

    float r2 = _OutlineThickness * 2.0 + _LineThickness;
    float cov2 = Band(dS, r2, aa);
    return mix(lit, _OutlineColor.rgb, cov1) * (1.0 - cov2);
}
void main(){ SV_Target = vec4(frag(vUv, vWorldPos), 1.0); }
