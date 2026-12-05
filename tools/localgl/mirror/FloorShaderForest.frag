#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
#define half float
#define half2 vec2
#define half3 vec3
#define half4 vec4
uniform float _WorldSizeIncrease; uniform vec4 _Color; uniform vec4 _Color2;
uniform vec4 _EdgeColor; uniform float _EdgeThickness; uniform vec4 _Rect;
uniform sampler2D _OffsetTex;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 vWp;
layout(location = 0) out vec4 SV_Target;
float Hash01(float x){ return fract(sin(round(x))*43758.546875)-0.5; }
vec3 frag(vec2 vUv, vec3 vWp){
                vec3 wc3 = vec4(0,0,0,1).xyz;
                float  wx0 = vWp.x - wc3.x;        // _129
                float  wz0 = vWp.z - wc3.z;        // _130
                float  jz  = wz0 + Hash01(wx0 * 600.0) * 0.005;   // _137
                float  jx  = wx0 + Hash01(jz  * 300.0) * 0.005;   // _144
                vec2 pw  = vec2(jx, jz);
                float  wsi     = _WorldSizeIncrease;
                vec2 halfExt = vec2(_Rect.x + wsi, _Rect.z + wsi * 0.58);
                float  rr      = abs(_Rect.w);                      // _m15.w
                vec2 q0 = max(abs(pw) - (halfExt - rr), 0.0);
                float  d0 = length(q0) + min(max(q0.x, q0.y), 0.0) - rr;
                vec2 q1 = max(abs(pw) - (halfExt + 0.03 - (rr + 0.03)), 0.0);
                float  d1 = length(q1) + min(max(q1.x, q1.y), 0.0) - (rr + 0.03);

                float s194 = 1.0 - d0;                    // _194 = 1 - _178
                float s195 = d1;                          // _195 = 1 - _193
                float sel  = (s195 <= 0.5) ? 1.0 : 0.0;   // _198
                vec3 base = mix(_Color.rgb, 1.0 - _Color.rgb, sel);

                float  aa  = max(abs(dFdx(s194)) + abs(dFdy(s194)), 1e-6);   // _215
                float  mid = 0.5 - aa * 0.5;                                // _217
                float  covIn = clamp01((s194 - mid) / aa);                 // _223
                vec3 inner = _Color2.rgb * clamp01(texture(_OffsetTex, vec2(jx, jz) * 1.5).rgb);
                vec3 albedo3 = mix(base, inner, covIn);
                float  r240 = 0.5 - _EdgeThickness;                  // _240
                float  r241 = r240 - aa * 0.5;                        // _241
                float  m245 = clamp01((s194 - r241) / aa);           // _245
                float  m249 = clamp01(((1.0 - s194) - r241) / aa);   // _249
                float  ring = m245 * m249;                            // _251
                vec3 albedo = mix(albedo3, _EdgeColor.rgb, ring);  // _260..262

                
return albedo;
}
void main(){ SV_Target = vec4(frag(vUv, vWp),1.0); }
