#version 450 core
// 端口 GenericCardShader: rounded-box SDF 卡体
uniform vec4  _Color;
uniform vec4  _Size;              // xy=半尺寸, z 未用
uniform float _BorderThickness;
layout(location = 1, component = 0) in vec2 TEXCOORD;
layout(location = 0) out vec4 SV_Target;
float HashSpan(float x) { return fract(sin(roundEven(x)) * 43758.546875) - 0.5; }
void main()
{
    float vy0 = (TEXCOORD.y - 0.5) * 0.33333334;
    float aa  = max(abs(dFdx(vy0)) + abs(dFdy(vy0)), 1e-5);
    float h1  = HashSpan((TEXCOORD.y - 0.5) * 150.0);   // _165 = (uv-0.5)*150, 不是 uv*150
    float ux  = TEXCOORD.x + h1 * 0.005;
    float h2  = HashSpan(ux * 150.0);
    float vy  = vy0 + h2 * 0.0016666667;
    vec2  halfSize = vec2(_Size.x - _BorderThickness, _Size.y - _BorderThickness);
    float d = length(max(vec2(abs(ux) - halfSize.x, abs(vy) - halfSize.y), vec2(0.0))) / aa;
    float k = min(d, 1.0);
    SV_Target = vec4(_Color.rgb * (1.0 - k), 1.0);
}
