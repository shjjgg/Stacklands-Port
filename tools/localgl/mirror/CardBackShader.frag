#version 450 core
// 端口 Assets/Shaders/Custom/CardBackShader.shader 的 FORWARDBASE albedo 段, 原封不动用 GLSL 重写
uniform sampler2D u_t0_s2;   // _MainTex
uniform vec3 u_color;        // _Color.rgb (= 原版 cb0._m6)
layout(location = 1, component = 0) in vec2 TEXCOORD;
layout(location = 0) out vec4 SV_Target;
void main()
{
    vec2 uv = TEXCOORD;
    float band = min(((fract((uv.x + uv.y) * 10.0) > 0.5) ? 1.0 : 0.0) + 0.8, 1.0);
    vec3 tex = texture(u_t0_s2, uv).rgb * u_color * band;
    bool outside_ = (uv.x < 0.13677685) || (uv.x > 0.86322314) || (uv.y < 0.05) || (uv.y > 0.95);
    vec3 albedo = outside_ ? vec3(0.0) : tex;
    SV_Target = vec4(albedo, 1.0);
}
