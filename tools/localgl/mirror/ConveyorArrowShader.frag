#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
uniform vec4 _Color; uniform vec4 _OutlineColor; uniform vec4 _Start; uniform vec4 _End;
uniform float _SideLength; uniform float _Noise; uniform float _LineThickness; uniform float _OutlineThickness;
uniform vec4 _Time;
layout(location = 3, component = 0) in vec3 vWp;
layout(location = 0) out vec4 SV_Target;
float SdfFractSin(float x) { return fract(sin(roundEven(x)) * 43758.546875) - 0.5; }
void SdfJitter(float wx, float wz, float noise, float timeY, out vec2 p)
{
    float h1 = SdfFractSin(wx * 1000.0);                                   // _105
    float z1 = wz + h1 * noise * 0.005;                                    // _110.._113
    float h2 = SdfFractSin(z1 * 500.0);                                    // _121
    float h3 = SdfFractSin((roundEven(z1 * 10.0) + timeY) * 250.0);            // _127.._133
    float x1 = wx + h2 * noise * 0.005 + h3 * 0.005;                       // _134
    float h4 = SdfFractSin((roundEven(x1 * 10.0) + timeY) * 250.0);            // _137.._143
    float z2 = z1 + h4 * 0.005;                                            // _144
    p = vec2(x1, z2);
}
float SdfArrowDist(vec2 p, vec2 a, vec2 b, float side)
{
    vec2 ab = b - a;
    float l2  = dot(ab, ab);
    float inv = 1.0 / sqrt(max(l2, 1e-12));

    float nx1 = (ab.x * inv - ab.y * inv) * side;   // _166
    float ny1 = (ab.y * inv + ab.x * inv) * side;   // _167
    float nx2 = (ab.x * inv + ab.y * inv) * side;   // _172
    float ny2 = (ab.y * inv - ab.x * inv) * side;   // _173

    float  t  = clamp01(dot(p - a, ab) / max(l2, 1e-12));   // _178.._180
    vec2 d1 = (p - a) - ab * t;                            // _183

    vec2 rel = p - b;                                      // _185.._186
    vec2 n1  = vec2(nx1, ny1);
    float  s1  = clamp01(-dot(rel, n1) / max(dot(n1, n1), 1e-12));
    vec2 d2  = rel + n1 * s1;                              // _198
    vec2 n2  = vec2(nx2, ny2);
    float  s2  = clamp01(-dot(rel, n2) / max(dot(n2, n2), 1e-12));
    vec2 d3  = rel + n2 * s2;                              // _213

    return min(min(length(d1), length(d2)), length(d3));     // _216
}
float SdfBand(float d, float r, float aa)
{
    return clamp01((d - (r - aa * 0.5)) / max(aa, 1e-9));
}

void main(){
  vec2 p; SdfJitter(vWp.x, vWp.z, _Noise, _Time.y, p);
  float d = SdfArrowDist(p, _Start.xy, _End.xy, _SideLength);
  float aa = abs(dFdy(d)) + abs(dFdx(d));
  float cov = SdfBand(d, _LineThickness, aa);          // _223~_228 半径 = _m10.x
  vec4 col = mix(_Color, _OutlineColor, cov);           // _246~_249
  float fade = 1.0 - cov;                               // _254~_256
  SV_Target = vec4(col.rgb * fade, col.a * fade);
}
