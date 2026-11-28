#ifndef SDF_ARROW_COMMON
#define SDF_ARROW_COMMON
// 逐指令直译自 shader_extract/glsl_exact/Custom__{ArrowSdf,ConveyorArrow}Shader__03_PS.glsl
// 哈希: _100.._105 (_98.._144 抖动链)
float SdfFractSin(float x) { return frac(sin(round(x)) * 43758.546875) - 0.5; }

// 抖动后的采样点 (_134, _144)。注意: 只有 h1/h2 乘 _Noise, h3/h4 不乘(原式如此)。
void SdfJitter(float wx, float wz, float noise, float timeY, out float2 p)
{
    float h1 = SdfFractSin(wx * 1000.0);                                   // _105
    float z1 = wz + h1 * noise * 0.005;                                    // _110.._113
    float h2 = SdfFractSin(z1 * 500.0);                                    // _121
    float h3 = SdfFractSin((round(z1 * 10.0) + timeY) * 250.0);            // _127.._133
    float x1 = wx + h2 * noise * 0.005 + h3 * 0.005;                       // _134
    float h4 = SdfFractSin((round(x1 * 10.0) + timeY) * 250.0);            // _137.._143
    float z2 = z1 + h4 * 0.005;                                            // _144
    p = float2(x1, z2);
}

// 箭形距离 = min(主干段, +45° 头翼段, -45° 头翼段) —— _154.._216
float SdfArrowDist(float2 p, float2 a, float2 b, float side)
{
    float2 ab = b - a;
    float l2  = dot(ab, ab);
    float inv = rsqrt(max(l2, 1e-12));

    float nx1 = (ab.x * inv - ab.y * inv) * side;   // _166
    float ny1 = (ab.y * inv + ab.x * inv) * side;   // _167
    float nx2 = (ab.x * inv + ab.y * inv) * side;   // _172
    float ny2 = (ab.y * inv - ab.x * inv) * side;   // _173

    float  t  = saturate(dot(p - a, ab) / max(l2, 1e-12));   // _178.._180
    float2 d1 = (p - a) - ab * t;                            // _183

    float2 rel = p - b;                                      // _185.._186
    float2 n1  = float2(nx1, ny1);
    float  s1  = saturate(-dot(rel, n1) / max(dot(n1, n1), 1e-12));
    float2 d2  = rel + n1 * s1;                              // _198
    float2 n2  = float2(nx2, ny2);
    float  s2  = saturate(-dot(rel, n2) / max(dot(n2, n2), 1e-12));
    float2 d3  = rel + n2 * s2;                              // _213

    return min(min(length(d1), length(d2)), length(d3));     // _216
}

// 覆盖度: (d - (r - 0.5*aa)) / aa, clamp 0..1 —— _226.._233 / _255.._261
float SdfBand(float d, float r, float aa)
{
    return saturate((d - (r - aa * 0.5)) / max(aa, 1e-9));
}
#endif

// 二次贝塞尔折线距离 === 原版 TransportArrow/EnergyCable/SewerPipe 的 t=0..1 step 0.1 循环。
// 返回: best 带符号最近距离, arc 该点沿折线的弧长, len 各段长度累加(_134)。
void SdfBezierPolyline(float2 p, float2 p0, float2 p1, float2 p2,
                       out float best, out float arc)
{
    best = 100000.0;
    arc  = 0.0;
    float acc = 0.0;
    float t = 0.0;
    for (int i = 0; i < 12; i++)
    {
        if (t > 1.0) break;
        float t0 = min(t, 1.0);
        float w0 = 1.0 - t0;
        float2 a = w0 * w0 * p0 + 2.0 * t0 * w0 * p1 + t0 * t0 * p2;
        float t1 = min(t + 0.1, 1.0);
        float w1 = 1.0 - t1;
        float2 b = w1 * w1 * p0 + 2.0 * t1 * w1 * p1 + t1 * t1 * p2;
        float2 seg = b - a;
        float2 rel = p - a;
        float  l2  = dot(seg, seg);
        float  s   = saturate(dot(rel, seg) / max(l2, 1e-12));
        float2 res = rel - seg * s;
        float  len = sqrt(max(l2, 1e-12));
        float  sd  = sqrt(dot(res, res)) * ((dot(float2(seg.y, -seg.x), rel) > 0.0) ? 1.0 : -1.0);
        if (abs(sd) < abs(best))
        {
            best = sd;
            arc  = s * len + acc;
        }
        acc += len;
        t += 0.1;
    }
}
