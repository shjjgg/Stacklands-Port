#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
// TransportArrowShader FORWARDBASE 尾段对照: 输出 col*(1-cov2) = 原版 _313..315
uniform vec4 _Color; uniform vec4 _OutlineColor; uniform vec4 _CircleColor;
uniform vec4 _Start; uniform vec4 _Middle; uniform vec4 _End;
uniform float _LineThickness; uniform float _OutlineThickness;
uniform float _CircleNoise; uniform float _IsBehind; uniform float _Noise;
uniform vec4 _Time;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 vWorldPos;
layout(location = 0) out vec4 SV_Target;

float FSin(float x){ return fract(sin(roundEven(x)) * 43758.546875) - 0.5; }

// 原版 TransportArrow 的抖动只用了前两个哈希(_118/_128), 没有 h3/h4
void BezierD(vec2 p, vec2 p0, vec2 p1, vec2 p2, out float best, out float arc)
{
    best = 100000.0; arc = 0.0;
    float acc = 0.0;
    float t = 0.0;
    for (int i = 0; i < 12; i++)
    {
        if (t > 1.0) break;
        float t0 = min(t, 1.0);
        float w0 = 1.0 - t0;
        vec2 a = w0 * w0 * p0 + 2.0 * t0 * w0 * p1 + t0 * t0 * p2;
        float t1 = min(t + 0.1, 1.0);
        float w1 = 1.0 - t1;
        vec2 b = w1 * w1 * p0 + 2.0 * t1 * w1 * p1 + t1 * t1 * p2;
        vec2 seg = b - a;
        vec2 rel = p - a;
        float l2 = dot(seg, seg);
        float s = clamp01(dot(rel, seg) / max(l2, 1e-12));
        vec2 res = rel - seg * s;
        float len = sqrt(max(l2, 1e-12));
        float sd = sqrt(dot(res, res)) * ((dot(vec2(seg.y, -seg.x), rel) > 0.0) ? 1.0 : -1.0);
        if (abs(sd) < abs(best)) { best = sd; arc = s * len + acc; }
        acc += len;
        t += 0.1;
    }
}

float Band(float d, float r, float aa){ return clamp01((d - (r - aa * 0.5)) / max(aa, 1e-9)); }

vec3 frag(vec2 uv, vec3 wp)
{
    float wx = wp.x, wz = wp.z;
    float h1 = FSin(wx * 1000.0);
    float z1 = wz + h1 * _Noise * 0.005;
    float h2 = FSin(z1 * 500.0);
    float x1 = wx + h2 * _Noise * 0.005;

    float best, arc;
    BezierD(vec2(x1, z1), _Start.xy, _Middle.xy, _End.xy, best, arc);

    float a  = abs(best);                                   // _210
    float aa = abs(dFdx(a)) + abs(dFdy(a));                 // _215
    bool behind = _IsBehind > 0.5;                          // _218
    float d125  = best * 125.0;                             // _236 (带符号)
    float u1 = arc * 125.0 + (FSin(best * 31250.0) * _CircleNoise) * 0.005;      // _243.._247
    float u2 = (d125 + (FSin(u1 * 250.0) * _CircleNoise) * 0.005) * 0.8;          // _253.._256
    bool circle = (sin(u1) * sin(u2)) > 0.15;                                    // _259/_260

    vec3 col = _Color.rgb;
    if (behind) col = _Color.rgb; else if (circle) col = _CircleColor.rgb;

    float r1 = _LineThickness + _OutlineThickness;
    float cov1 = Band(a, r1, aa);
    vec3 col2 = mix(col, _OutlineColor.rgb, cov1);
    float r2 = _LineThickness + _OutlineThickness * 2.0;
    float cov2 = Band(a, r2, aa);
    return col2 * (1.0 - cov2);
}
void main(){ SV_Target = vec4(frag(vUv, vWorldPos), 1.0); }
