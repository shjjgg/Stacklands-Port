#version 450 core
uniform vec4 _Color; uniform vec4 _Color2; uniform vec4 _Color3; uniform vec4 _PauseColor;
uniform float _FillAmount; uniform float _Pause;
layout(location = 1, component = 0) in vec2 vUv;
layout(location = 0) out vec4 SV_Target;
vec3 frag(vec2 vUv){

                float x = vUv.x, y = vUv.y;

                float h1 = fract(sin(roundEven(y * 150.0)) * 43758.546875) - 0.5;   // _175
                float xs = x + h1 * 0.01;                                       // _178
                float h2 = fract(sin(roundEven(xs * 150.0)) * 43758.546875) - 0.5;   // _184
                float ys = y + h2 * 0.05;                                       // _185

                float dx = abs(dFdx(xs)) + abs(dFdy(xs));                          // _194
                float dy = abs(dFdx(ys)) + abs(dFdy(ys));                          // _195
                float bandW = max(dy * 0.26666668, 1e-6);                        // _196

                float yy = ys - 0.5;                                             // _197
                float xx = xs - 0.029999999;                                     // _198
                float rem = 1.0 - xx * 1.06382978;                               // _200

                float horiz = clamp((0.97000003 - xs) / max(dx,1e-6), 0.0, 1.0)
                            * clamp(xx / max(dx,1e-6), 0.0, 1.0);                // _206
                float t1 = clamp((yy * 0.26666668 + 0.069999993) / bandW, 0.0, 1.0); // _209
                float t2 = clamp((0.56999999 - (yy * 0.26666668 + 0.5)) / bandW, 0.0, 1.0); // _213
                float band = horiz * t1 * t2;                                    // _215

                vec3 grad = mix(_Color.rgb, _Color2.rgb, band);               // _230.._232
                float aaRem = max(abs(dFdy(rem)) + abs(dFdx(rem)), 1e-6);          // _262
                float fill = band <= 0.0 ? 0.0
                           : clamp((rem - _FillAmount) / aaRem, 0.0, 1.0);        // _266
                vec3 fillCol = _Pause >= 0.5 ? _PauseColor.rgb : _Color3.rgb;   // _m12 / _m10
                vec3 albedo = mix(grad, fillCol, fill);                       // _270.._272

                
return albedo;
}
void main(){ SV_Target = vec4(frag(vUv),1.0); }
