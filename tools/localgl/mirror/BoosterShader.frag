#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
#define half float
#define half2 vec2
#define half3 vec3
#define half4 vec4
uniform vec3 _WorldSpaceCameraPos;
uniform vec4 _Color; uniform vec4 _Color2; uniform vec4 _IconColor;
uniform sampler2D _IconTex; uniform sampler2D _RainbowTex;
uniform vec4 _IconUV; uniform float _HasIcon; uniform float _Foil;
layout(location = 1, component = 0) in vec2 TEXCOORD;
layout(location = 3, component = 0) in vec3 TEXCOORD2;
layout(location = 0) out vec4 SV_Target;
vec4 BoosterIcon(vec2 rc)
{
    vec2 f = clamp(rc, 0.0, 1.0);
    return texture(_IconTex, _IconUV.zw + f * _IconUV.xy);
}

float HashRaw(float x) { return fract(sin(roundEven(x)) * 43758.546875); }

vec3 BoosterAlbedo(vec2 uv, vec3 worldPos)
{
    float d1 = HashRaw(uv.y * 150.0);
    float ux = uv.x + d1 * 0.005;
    float d2 = HashRaw(ux * 150.0);
    float uy = uv.y + d2 * 0.005;

    float aaU = max(abs(dFdx(ux)) + abs(dFdy(ux)), 1e-5);
    float aaV = max(abs(dFdx(uy)) + abs(dFdy(uy)), 1e-5);
    vec2 packUv = vec2((uv.x - 0.5) * 1.75 + 0.5, (uv.y - 0.4) * 1.75 + 0.4);
    float  inRect = step(0.0, packUv.x) * step(packUv.x, 1.0) * step(0.0, packUv.y) * step(packUv.y, 1.0);
    vec2 f = clamp(packUv, 0.0, 1.0);
    vec4 ic = texture(_IconTex, _IconUV.zw + f * _IconUV.xy);
    float  r0 = ic.r;
    float  a0 = ic.a * _HasIcon;
    vec2 cp = vec2((uv.x - 0.5) * 1.75, (uv.y - 0.4) * 1.75 - 0.1);
    float  T  = 1.0 - clamp01((length(cp) - 0.400390625) / aaU);
    vec3 viewDir = normalize(worldPos - _WorldSpaceCameraPos);
    float  fy = 2.0 * uv.y - 5.0 * viewDir.z;
    float  fx = (uv.x + uv.y) - 5.0 * viewDir.x + 0.02 * sin(fy * 10.0);
    vec3 foil = texture(_RainbowTex, vec2(fx, fy + 0.02 * cos(fx * 30.0))).rgb;

    vec3 ccol = mix(_Color.rgb, _Color2.rgb, T);              // L279~L284
    float  w    = 1.0 - r0 * inRect;                             // L285 原版: 1 - fma(_228,-_225,_225) = 1 - r0*inRect
    vec3 ink  = mix(_Color.rgb, _IconColor.rgb, w);           // L291~L293
    vec3 albedo = ccol + (a0 * inRect) * (ink - ccol) + 0.5 * foil;   // L294~L296 / L318~L320
    float frame = clamp01((ux - 0.11677685) / aaU) * clamp01((0.88322314 - ux) / aaU)
                * clamp01((uy - 0.03)        / aaV) * clamp01((0.97 - uy)       / aaV);
    return albedo * frame;
}

void main(){ SV_Target = vec4(BoosterAlbedo(TEXCOORD, TEXCOORD2), 1.0); }
