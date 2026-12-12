#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
#define half float
#define half2 vec2
#define half3 vec3
#define half4 vec4

uniform vec4 _Color; uniform vec4 _Color2; uniform vec4 _IconColor; uniform vec4 _BorderColor;
uniform vec4 _IconUV; uniform vec4 _Time; uniform vec3 _WorldSpaceCameraPos;
uniform float _Foil; uniform float _Damaged; uniform float _ShineStrength; uniform float _SparkleIntensity;
uniform float _HasSecondaryIcon; uniform float _IsChest; uniform float _HasOutputDir; uniform float _FlipIcon;
uniform sampler2D _MainTex; uniform sampler2D _IconTex; uniform sampler2D _SecondaryTex;
uniform sampler2D _RainbowTex; uniform sampler2D _DamagedTex;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 0) out vec4 SV_Target;

vec3 frag(vec2 vUv, vec3 vWp){

    vec3 viewDir = normalize(_WorldSpaceCameraPos - vWp);
<<<<<<< HEAD
                float j1 = fract(sin(round(vUv.y * 150.0)) * 43758.546875);
                float jx = vUv.x + j1 * 0.005;
                float j2 = fract(sin(round(jx * 150.0)) * 43758.546875);
=======
                float j1 = fract(sin(roundEven(vUv.y * 150.0)) * 43758.546875);
                float jx = vUv.x + j1 * 0.005;
                float j2 = fract(sin(roundEven(jx * 150.0)) * 43758.546875);
>>>>>>> develop
                float jy = vUv.y + j2 * 0.005;
                float aaU = max(abs(dFdx(jx)) + abs(dFdy(jx)), 1e-5);   // _224
                float aaV = max(abs(dFdx(jy)) + abs(dFdy(jy)), 1e-5);   // _225
                float hsi     = (_HasSecondaryIcon > 0.5) ? 1.0 : 0.0;
                float isChest = (_IsChest > 0.5) ? 1.0 : 0.0;
                float pivot = (isChest > 0.5) ? ((hsi > 0.5) ? 0.55 : 0.5) : ((hsi > 0.5) ? 0.5 : 0.45);
                float zoom  = (hsi > 0.5 || isChest > 0.5) ? 2.0 : 1.75;
                vec2 iconUv = vec2((1.0 - vUv.x - 0.5) * zoom + 0.5,
                                       (1.0 - vUv.y - pivot) * zoom + pivot);
                if (_FlipIcon > 0.5) iconUv.x = 1.0 - iconUv.x;
                float inX  = step(0.0, iconUv.x) * step(iconUv.x, 1.0);
                float inXY = inX * step(0.0, iconUv.y) * step(iconUv.y, 1.0);
                float k272 = 1.0 - inXY;
                vec2 clampUv = clamp(iconUv, 0.0, 1.0);
                vec2 artUv = clampUv * _IconUV.xy + _IconUV.zw;   // 端口扩展: 图集矩形
                vec4 s0 = texture(_IconTex, artUv);
                vec4 s1 = texture(_SecondaryTex, clampUv);
                float w0 = inXY;
                float w1 = s1.a * inXY;
                float shim = (fract((_Time.z * 2.0 + vUv.x + vUv.y) * 0.02) >= 0.99) ? 1.0 : 0.0;
                float foilOn = (_Foil > 0.5) ? 1.0 : 0.0;
                float dmgOn  = (_Damaged != 0.0) ? 1.0 : 0.0;
                vec3 baseCol = _Color.rgb + foilOn * shim * _ShineStrength;
                vec2 ringP = vec2((1.0 - vUv.x - 0.5) * zoom,
                                      (1.0 - vUv.y - pivot) * zoom + pivot - 0.5);
                float  ringD = (hsi > 0.5) ? max(abs(ringP.y), abs(ringP.x)) : length(ringP);
                float  ring  = 1.0 - clamp01((ringD - 0.400390625) / aaU);
                vec3 halo  = mix(baseCol, _Color2.rgb, ring);      // _354.._359
                float  topW = (jy >= 0.2) ? 0.0 : 1.0;
                vec3 topC = mix(halo, _Color2.rgb, topW);          // _362.._367
                float  tone0 = mix(1.0, s0.r, s0.a);
                vec3 paper = mix(_Color.rgb, _IconColor.rgb, 1.0 - tone0 * (1.0 - k272));
                vec3 c1    = mix(topC, paper, w0);
                float  both0 = (hsi == 0.0 && isChest == 0.0) ? 1.0 : 0.0;
                float  tone1 = mix(1.0, s1.r, s1.a);                  // v1.12 同上
                vec3 ink   = mix(_Color.rgb, _IconColor.rgb, 1.0 - tone1 * (1.0 - k272));
                vec3 c2    = (both0 > 0.5) ? c1 : mix(c1, ink, w1);
                if (foilOn > 0.5)
                {
                    float wobA = jx + jy - viewDir.x * 5.0;
                    float wobB = jy * 2.0 - viewDir.z * 5.0;
                    float rwX  = wobA + sin(wobB * 10.0) * 0.02;
                    vec2 rw  = vec2(rwX, wobB + cos(rwX * 30.0) * 0.02);
                    c2 += texture(_RainbowTex, rw).rgb * _SparkleIntensity;
                }
                float b1    = clamp01((jy - (0.19 - aaV * 0.5)) / aaV);
                float b2    = 1.0 - clamp01((jy - (0.21 - aaV * 0.5)) / aaV);
                float inner = clamp01((jx - 0.11677685) / aaU) * clamp01((0.88322317 - jx) / aaU)
                            * clamp01((jy - 0.03) / aaV) * clamp01((0.97 - jy) / aaV);
                float frame = inner * (1.0 - b1 * b2);
                vec3 albedo = mix(_BorderColor.rgb, c2, frame);
                if (dmgOn > 0.5)
                {
                    float tA = jy * 10.0;
                    float tB = jx * 10.0;
                    float sA = sin(tA) * (abs(fract(tA) * 2.0 - 1.0) - 0.5);
                    float sB = sin(tB) * (abs(fract(tB) * 2.0 - 1.0) - 0.5);
                    float uxA = jx + sA * 0.02;
                    float uyA = jy + sB * 0.02;
                    float mxA = clamp01((uxA - 0.0897768512) / aaU) * clamp01((0.9102231264 - uxA) / aaU);
                    float myA = clamp01((uyA - 0.003) / aaV) * clamp01((0.9969999790 - uyA) / aaV);
                    if (mxA * myA - 0.1 < 0.0) discard;
                    float dmgMask = (texture(_DamagedTex, vec2(uxA, uyA)).a >= 0.5) ? 1.0 : 0.0;
                    albedo *= (1.0 - 0.4 * dmgMask);
                }

    

return vec3(frame);
}
void main(){ SV_Target = vec4(frag(vUv, vec3(0.0, 0.0, 1.0)), 1.0); }
