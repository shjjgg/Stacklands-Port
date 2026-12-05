#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
#define half float
#define half2 vec2
#define half3 vec3
#define half4 vec4
uniform vec4 _Time;
uniform vec3 _WorldSpaceCameraPos;
vec3 UnityWorldSpaceViewDir(vec3 w) { return _WorldSpaceCameraPos - w; }
uniform vec4 _Color; uniform vec4 _Color2; uniform vec4 _IconColor; uniform vec4 _BorderColor;
uniform sampler2D _IconTex; uniform sampler2D _MainTex; uniform sampler2D _SecondaryTex;
uniform sampler2D _RainbowTex; uniform sampler2D _DamagedTex;
uniform vec4 _IconUV; uniform float _FlipIcon; uniform float _Foil; uniform float _Damaged;
uniform float _ShineStrength; uniform float _SparkleIntensity; uniform float _HasSecondaryIcon;
uniform float _IsChest; uniform float _HasOutputDir;
layout(location = 1, component = 0) in vec2 TEXCOORD;
layout(location = 2, component = 0) in vec3 TEXCOORD1;
layout(location = 3, component = 0) in vec3 TEXCOORD2;
layout(location = 0) out vec4 SV_Target;
__CARDALBEDO__
void main()
{
    vec3 albedo = CardAlbedo(TEXCOORD, TEXCOORD2);
    SV_Target = vec4(albedo, 1.0);
}
