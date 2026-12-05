#version 450 core
// SuperSampled Texture PS: texture(t0, uv, bias) * _Color * 顶点色
uniform sampler2D _MainTex; uniform vec4 _Color; uniform float _Bias;
layout(location = 1, component = 0) in vec2 TEXCOORD;
layout(location = 0) out vec4 SV_Target;
void main()
{
    vec4 tex = texture(_MainTex, TEXCOORD, _Bias);
    SV_Target = tex * _Color;
}
