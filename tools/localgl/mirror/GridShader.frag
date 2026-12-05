#version 450 core
#define clamp01(x) clamp((x), 0.0, 1.0)
// GridShader FORWARDBASE: 只对照"网格覆盖度"(原版 _215), 这是决定网格线粗细/亮度的量。
uniform float _GridWidth; uniform float _GridHeight;
uniform float _LineWidth; uniform float _GridAlpha;
uniform vec4 _Color;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 3, component = 0) in vec3 vWorldPos;
layout(location = 0) out vec4 SV_Target;

vec3 frag(vec2 uv, vec3 wp)
{
    vec2 cell = wp.xz / vec2(_GridWidth, _GridHeight);   // _163/_164
    vec2 f    = fract(cell) + 0.5;                        // _167/_168
    vec2 fr   = fract(f);                                 // _172/_173
    vec2 m    = vec2(f.x >= 0.0 ? fr.x : -fr.x, f.y >= 0.0 ? fr.y : -fr.y);  // _176/_177
    float hw  = _LineWidth - 0.01;                        // _181
    vec2 up   = clamp01((m - hw) * 50.0);                 // _184~_187
    vec2 dn   = clamp01((1.0 - (hw + m)) * 50.0);         // _195~_202
    vec2 su   = up * up * (3.0 - 2.0 * up);               // _192/_193
    vec2 sd   = dn * dn * (3.0 - 2.0 * dn);               // _207/_208
    float interior = su.x * su.y * sd.x * sd.y;           // _209
    float cov = (1.0 - interior) * _GridAlpha * 0.5;      // _214/_215
    return vec3(cov);
}
void main(){ SV_Target = vec4(frag(vUv, vWorldPos), 1.0); }
