#version 450 core
// SpiritTransitionEffect PS: 各通道按各自偏移采样同一贴图
uniform sampler2D _MainTex; uniform float _Weight;
layout(location = 1, component = 0) in vec2 TEXCOORD;
layout(location = 0) out vec4 SV_Target;
void main()
{
    vec2 uv = TEXCOORD;
    vec4 o;
    o.z = texture(_MainTex, uv + _Weight * vec2(0.0023847599513828754, 0.009711483493447304)).z;
    o.w = texture(_MainTex, uv).w;
    o.x = texture(_MainTex, uv + _Weight * vec2(0.009999999776482582, 0.0)).x;
    o.y = texture(_MainTex, uv + _Weight * vec2(0.00789992231875658, 0.006131168454885483)).y;
    SV_Target = vec4(o.x, o.y, o.z, o.w);
}
