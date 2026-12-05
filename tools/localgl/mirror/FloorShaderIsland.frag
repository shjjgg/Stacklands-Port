#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
#define half float
#define half2 vec2
#define half3 vec3
#define half4 vec4
uniform vec4 _Rect; uniform float _IslandDownsize;
uniform vec4 _WaterColor; uniform vec4 _FaceColor; uniform vec4 _EdgeColor; uniform vec4 _OutlineColor;
uniform float _EdgeThickness; uniform sampler2D _SdfTex; uniform vec4 _Time;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 vWp;
layout(location = 0) out vec4 SV_Target;
float Hash01(float x){ return fract(sin(round(x))*43758.546875)-0.5; }
vec3 frag(vec2 vUv, vec3 vWp){
                vec3 oc = vec4(0,0,0,1).xyz;
                vec2 p  = vUv;
                float  wy = vWp.y - oc.y;
                vec2 halfB = vec2(_Rect.x + _IslandDownsize, _Rect.z + _IslandDownsize * 0.58);
                float  wz0 = vWp.z - oc.z;
                vec2 pW  = vWp.xz - oc.xz;
                float  h1  = Hash01(wz0 * 600.0);                  // L142~L147
                float  wz1 = wz0 + h1 * 0.005;                     // L148   (_148)
                float  h2  = Hash01(wz1 * 300.0);                  // L149~L154
                float  wx1 = pW.x + h2 * 0.005;                     // L155   (_155)
                vec3 q0 = vec3(max(abs(wx1) - halfB.x, 0.0), max(abs(wy) - _Rect.y, 0.0), max(abs(wz1) - halfB.y, 0.0));
                float  d0 = length(q0) - _Rect.w;                   // _174
                float  s0 = 1.0 - d0;                                // _189 (主覆盖率)
                vec3 q1 = vec3(max(abs(wx1) - (halfB.x + 0.03), 0.0), max(abs(wy) - (_Rect.y + 0.03), 0.0), max(abs(wz1) - (halfB.y + 0.03), 0.0));
                float  d1 = length(q1) - (_Rect.w + 0.03);           // _188
                float  s1 = 1.0 - d1;                                // _190
                vec4 wave = texture(_SdfTex, vec2(wx1 * 0.1 + _Time.y * 0.2, wz1 * 0.1 + _Time.y * 0.2));
                float  wxs = abs((wave.y * 2.0 - 1.0) * 0.1 + wx1);   // _223
                float  wzs = abs((wave.x * 2.0 - 1.0) * 0.1 + wz1);   // _224  (抖动坐标 _148)
                float  qy  = q0.y;
                vec3 qa = vec3(max(wxs - (halfB.x + 1.0), 0.0), qy, max(wzs - (halfB.y + 1.0), 0.0));
                float  dA = length(qa) - 0.5;                         // _234
                float  bA = (dA <= 0.3) ? 1.0 : 0.0;                  // _237
                vec3 cA = vec3(1.0 + bA * (_WaterColor.r - 1.0), bA * _WaterColor.g, bA * _WaterColor.b);
                vec3 qb = vec3(max(wxs - (halfB.x + 0.7), 0.0), qy, max(wzs - (halfB.y + 0.7), 0.0));
                float  dB = length(qb) - 0.5;                          // _254
                float  bB = (dB <= 0.0) ? 1.0 : 0.0;                   // _258
                vec3 cB = cA + bB * (1.0 - cA);                       // _262~264 原版 mad(t,1-x,x), 不是 lerp
                vec3 qc = vec3(max(wxs - (halfB.x + 0.6), 0.0), qy, max(wzs - (halfB.y + 0.6), 0.0));
                float  dC = length(qc) - 0.5;                          // _271~273
                float  bC = (dC <= 0.0) ? 1.0 : 0.0;                   // _275
                vec3 cC = mix(cB, _FaceColor.rgb, bC);               // _284~286
                float  bIn = (d1 <= 0.5) ? 1.0 : 0.0;                  // _289
                vec3 cD = cC + bIn * (1.0 - cC);                      // _293~295 原版 mad(t,1-x,x), 不是 lerp
                float  aa0 = max(abs(dFdx(s0)) + abs(dFdy(s0)), 1e-5);  // _300
                float  mid0 = 0.5 - aa0 * 0.5;                          // _302
                float  s1a = 1.0 - d0;                                   // _189
                float  k0 = clamp01((s1a - mid0) / aa0);                // _304/_306/_307/_308
                vec3 cE = mix(cD, _FaceColor.rgb, k0);               // _312~314
                float  seamT = halfB.y - 0.9;                           // _315
                float  inPl  = (s0 >= 0.5) ? 1.0 : 0.0;                 // _321
                float  wzS   = wz0 + Hash01(wx1 * 600.0) * 0.005;        // _191/_198/_200
                float  m322 = inPl * step(seamT, wzS);                   // _322
                vec3 cF = mix(cE, _EdgeColor.rgb, m322);              // _331~333
                float  axz = max(abs(dFdx(wx1)) + abs(dFdy(wx1)), 1e-5);
                float  sb1 = clamp01((wzS - (seamT - 0.01)) / axz);     // _341
                float  sb2 = clamp01((wzS - (seamT + 0.01)) / axz);     // _342
                float  band = inPl * sb1 * (1.0 - sb2);                   // _346/_347
                vec3 cG = cF * (1.0 - band);                            // _351~353
                float  rIn  = 0.5 - _EdgeThickness;                      // _356
                float  rLo  = rIn - aa0 * 0.5;                            // _357
                float  rr   = clamp01(((1.0 - s0) - rLo) / aa0) * clamp01((s0 - rLo) / aa0); // _367
                vec3 albedo = mix(cG, _OutlineColor.rgb, rr);           // _376~378

                albedo *= vec3(1.0);                                   // L325: albedo * TEXCOORD2(顶点色)

                
return albedo;
}
void main(){ SV_Target = vec4(frag(vUv, vWp),1.0); }
