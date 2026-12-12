#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
// EnergyCableShader FORWARDBASE 尾段对照: 输出 albedo = 原版 _361.._363
uniform vec4 _Color; uniform vec4 _OutlineColor;
uniform vec4 _Start; uniform vec4 _Middle; uniform vec4 _End;
uniform float _LineThickness; uniform float _OutlineThickness; uniform float _Noise;
uniform float _DrawCircle; uniform float _IsBehind; uniform vec4 _Time;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 vWorldPos;
layout(location = 0) out vec4 SV_Target;

float FSin(float x){ return fract(sin(roundEven(x)) * 43758.546875) - 0.5; }

void Jitter(float wx, float wz, float noise, float timeY, out vec2 p)
{
    float h1 = FSin(wx * 1000.0);
    float z1 = wz + h1 * noise * 0.005;
    float h2 = FSin(z1 * 500.0);
    float h3 = FSin((roundEven(z1 * 10.0) + timeY) * 250.0);
    float x1 = wx + h2 * noise * 0.005 + h3 * 0.005;
    float h4 = FSin((roundEven(x1 * 10.0) + timeY) * 250.0);
    p = vec2(x1, z1 + h4 * 0.005);
}

void BezierD(vec2 p, vec2 p0, vec2 p1, vec2 p2, out float best, out float arc)
{
    best = 100000.0; arc = 0.0; float acc = 0.0; float t = 0.0;
    for (int i = 0; i < 12; i++)
    {
        if (t > 1.0) break;
        float t0 = min(t, 1.0); float w0 = 1.0 - t0;
        vec2 a = w0 * w0 * p0 + 2.0 * t0 * w0 * p1 + t0 * t0 * p2;
        float t1 = min(t + 0.1, 1.0); float w1 = 1.0 - t1;
        vec2 b = w1 * w1 * p0 + 2.0 * t1 * w1 * p1 + t1 * t1 * p2;
        vec2 seg = b - a; vec2 rel = p - a;
        float l2 = dot(seg, seg);
        float s = clamp01(dot(rel, seg) / max(l2, 1e-12));
        vec2 res = rel - seg * s;
        float len = sqrt(max(l2, 1e-12));
        float sd = sqrt(dot(res, res)) * ((dot(vec2(seg.y, -seg.x), rel) > 0.0) ? 1.0 : -1.0);
        if (abs(sd) < abs(best)) { best = sd; arc = s * len + acc; }
        acc += len; t += 0.1;
    }
}

float Band(float d, float r, float aa){ return clamp01((d - (r - aa * 0.5)) / max(aa, 1e-9)); }

vec3 frag(vec2 uv, vec3 wp)
{
    vec2 p; Jitter(wp.x, wp.z, _Noise, _Time.y, p);
    float best, arc;
    BezierD(p, _Start.xy, _Middle.xy, _End.xy, best, arc);

    float s40   = sin(arc * 40.0);
    float dCirc = length(p - _End.xy) - 0.03;
    float dWave = abs(best + s40 * 0.02);
    float dWave2 = abs(best - s40 * 0.02);
    float d     = (_DrawCircle > 0.5) ? min(dCirc, dWave) : dWave;
    float aa    = abs(dFdy(d)) + abs(dFdx(d));

    float r1    = _OutlineThickness + _LineThickness;
    float cov1  = Band(d, r1, aa);
    vec3  colA  = mix(_Color.rgb, _OutlineColor.rgb, cov1);

    bool  pulse = (-0.5 - d * 40.0) < cos(arc * 40.0);
    float covL  = Band(d, _LineThickness, aa);
    vec3  colB  = pulse ? mix(colA, _Color.rgb, covL) : colA;

    float r2    = _OutlineThickness * 2.0 + _LineThickness;
    float cov2  = Band(dWave2, r1, aa);
    vec3  colC  = mix(colB, _OutlineColor.rgb, cov2);

    float cov3  = Band(dWave2, r2, aa) * Band(d, r2, aa);
    bool  behind = _IsBehind < 0.5;
    if (!behind) return mix(_Color.rgb, _OutlineColor.rgb, covL) * (1.0 - cov1);
    return colC * (1.0 - cov3);
}
void main(){ SV_Target = vec4(frag(vUv, vWorldPos), 1.0); }
