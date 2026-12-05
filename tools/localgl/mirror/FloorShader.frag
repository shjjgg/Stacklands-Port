#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
#define half float
#define half2 vec2
#define half3 vec3
#define half4 vec4
uniform float _WorldSizeIncrease; uniform vec4 _Color; uniform vec4 _Color2;
uniform sampler2D _OffsetTex; uniform vec4 _StoneColor; uniform vec4 _StoneEdge;
uniform vec4 _EdgeColor; uniform float _EdgeThickness; uniform sampler2D _MainTex;
uniform float _Glossiness; uniform float _Metallic; uniform vec4 _Rect;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 vWorldPos;
layout(location = 0) out vec4 SV_Target;
float Hash01(float x){ return fract(sin(round(x))*43758.546875)-0.5; }
vec3 frag(vec2 vUv, vec3 vWorldPos){
                vec3 wc3 = vec4(0,0,0,1).xyz;
                float pw0x = vWorldPos.x - wc3.x;
                float pw0z = vWorldPos.z - wc3.z;
                float n1 = Hash01(pw0x * 600.0);          // _136/_141
                float py = pw0z + n1 * 0.005;             // _142
                float n2 = Hash01(py * 300.0);            // _143/_148
                float px = pw0x + n2 * 0.005;             // _149
                vec2 pw  = vWorldPos.xz - wc3.xz;
                float  wsi     = _WorldSizeIncrease;
                vec2 halfExt = vec2(_Rect.x + wsi, _Rect.z + wsi * 0.58);
                float  rr  = clamp(abs(_Rect.w), 0.0, min(halfExt.x, halfExt.y) - 0.01);
                vec2 q   = max(abs(pw) - halfExt, 0.0);
                float  d2  = length(q) - _Rect.w;
                float  s185 = 1.0 - d2;                    // L185
                vec2 qb  = max(abs(pw) - (halfExt + 0.03), 0.0);
                float  dB  = length(qb) - (_Rect.w + 0.03);   // L189: _m16.w + 0.03, 再取负
                float  s200 = 1.0 - dB;
                float  inOuter = step(0.5, s200);           // L176/L212: (1-s200)<=0.5 ⇒ 内侧
                vec3 stoneBase = mix(_StoneColor.rgb, vec3(1,1,1), inOuter);
                float  aa185 = max(abs(dFdx(s185)) + abs(dFdy(s185)), 1e-5);
                float  mid185 = 0.5 - aa185 * 0.5;         // L231
                float  k237 = clamp01((s185 - mid185) / aa185);  // L236/L237
                vec3 texc = clamp01(texture(_OffsetTex, vec2(px, py) * 1.5).rgb);
                vec3 albedo = mix(stoneBase, _Color2.rgb * texc, k237);
                float  inStone = step(0.5, s185);          // L196: _258
                float  wz = pw0z + Hash01(px * 600.0) * 0.002;   // _152/_203~_207
                float  wx = pw.x;                          // L174: _208 ≈ worldX
                float  seamT = halfExt.y - 0.9;            // L193: _123 - 0.9
                float  m259 = inStone * step(seamT, wz);    // L197
                albedo = mix(albedo, _StoneColor.rgb, m259);          // L201~L203 (_m12)
                float  aaX  = max(abs(dFdx(wx)) + abs(dFdy(wx)), 1e-5);  // L204/L275
                float  b1   = clamp01((wz - (seamT - 0.01)) / aaX);   // L205/L278 (0.91 带)
                float  b2   = clamp01((wz - (seamT + 0.01)) / aaX);   // L206/L279 (0.89 带)
                float  band = inStone * b1 * (1.0 - b2);               // L210/L211/L284
                albedo *= (1.0 - band);                                // L212~L214: 压到黑
                float  ringIn = 0.5 - _EdgeThickness;      // L215: _293
                float  ringLo = ringIn - aa185 * 0.5;      // L216
                float  m298 = (s185 - ringLo) / aa185;      // L219
                float  m302 = ((1.0 - s185) - ringLo) / aa185;  // L222
                float  ring = clamp01(m298) * clamp01(m302);  // L223
                albedo = mix(albedo, _EdgeColor.rgb, ring);   // L227~L229 (_m10)

                
return albedo;
}
void main(){ SV_Target = vec4(frag(vUv, vWorldPos),1.0); }
