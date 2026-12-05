#version 450 core
// SpiritImageEffect PS: 输出 = 原版 texture(uv+畸变) 的 rgb
uniform sampler2D _MainTex; uniform float _Weight; uniform vec4 _Time;
layout(location = 1, component = 0) in vec2 TEXCOORD;
layout(location = 0) out vec4 SV_Target;
void main()
{
    float t = _Time.z, w = _Weight;
    float sx = sin(TEXCOORD.y * 20.0 + t);
    float x2 = sx * w * 0.001 + TEXCOORD.x;
    float sy = cos(x2 * 15.0 + t);
    float y2 = sy * w * 0.001 + TEXCOORD.y;
    SV_Target = vec4(texture(_MainTex, vec2(x2, y2)).rgb, 1.0);
}
