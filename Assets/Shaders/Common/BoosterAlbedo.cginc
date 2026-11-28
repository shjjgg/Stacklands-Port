// 自动抽取自 BoosterShader.shader 的共享 albedo (FORWARDBASE 与 FORWARDADD 共用同一 surf 函数)
// 依赖外部声明: _Color _Color2 _IconColor _MainTex _IconTex _IconUV _HasIcon _Glossiness _Metallic
float4 BoosterIcon(float2 rc)
            {
                float2 f = frac(rc);
                float4 t = tex2D(_IconTex, _IconUV.zw + f * _IconUV.xy);
                t.rgb *= t.a * _HasIcon;
                return t;
            }

            float HashRaw(float x) { return frac(sin(round(x)) * 43758.546875); }

            float3 BoosterAlbedo(float2 uv, float3 worldPos)
            {
                float d1 = HashRaw(uv.y * 150.0);
                float ux = uv.x + d1 * 0.005;
                float d2 = HashRaw(ux * 150.0);
                float uy = uv.y + d2 * 0.005;

                float aaU = max(abs(ddx(ux)) + abs(ddy(ux)), 1e-5);
                float aaV = max(abs(ddx(uy)) + abs(ddy(uy)), 1e-5);

                float2 packUv = float2((uv.x - 0.5) * 1.75 + 0.5, (uv.y - 0.4) * 1.75 + 0.4);
                float  inX = step(0.0, packUv.x) * step(packUv.x, 1.0);
                float  inRect = step(0.0, packUv.y) * inX * step(packUv.y, 1.0);

                float4 pack = tex2D(_MainTex, packUv);
                float  masked = pack.a * inRect;                 // L232

                // 视野方向(世界空间)
                float3 Vw = normalize(worldPos - _WorldSpaceCameraPos);
                float  rA = (uv.y + uv.x) - Vw.z * 5.0;          // L241/L246
                float  rB = (uv.y + uv.y) - Vw.x * 5.0;          // L242
                float  rU = rA + sin(rB * 10.0) * 0.02;
                float  rV = rB + cos(rU * 30.0) * 0.02;
                // v0.68: 原版这里采的是 t1 —— 属性顺序是 _MainTex(t0) / _IconTex(t1) / _RainbowTex(t2),
                // 所以扭曲采样该用 _IconTex(卡包内容图标), 不是 _RainbowTex。
                // 证据: spec 属性表顺序 + Boosterpack.cs L115 propBlock.SetTexture("_IconTex", PackData.Icon.texture)。
                // 端口此前声明了 _IconTex 却从未采样(审计 0 次), 卡包内容因此永远拿不到图。
                // v0.78: 与正面同一处修正 —— 我们的 t1 是 sprite 所在贴图(图标只占中间矩形),
                // 照搬 (u+v)-Vz*5 的大位移会采到大片透明区, 而导出 PNG 透明区留着白色 RGB, ×0.5 抬亮整面。
                // 改为只在 sprite 矩形内按 0..1 采一次, 并把透明区 RGB 归零(原版 DXT5 透明区为黑)。
                float4 rain = BoosterIcon(float2(rU, rV));

                // 圆点
                float2 cp = float2((uv.x - 0.5) * 1.75, (uv.y - 0.4) * 1.75 - 0.1);
                float  circle = 1.0 - saturate((length(cp) - 0.400390625) / aaU);

                float3 glow = lerp(_Color.rgb, _Color2.rgb, circle);          // L279~284
                float  inkT = 1.0 - pack.r * inRect;                          // L285
                float3 ink  = lerp(_Color.rgb, _IconColor.rgb, inkT);         // L291~299
                float3 albedo = glow + masked * (ink - glow) + rain.rgb * 0.5; // L318~320

                float frame = saturate((ux - 0.11677685) / aaU) * saturate((0.88322314 - ux) / aaU)
                            * saturate((uy - 0.03)       / aaV) * saturate((0.97 - uy)        / aaV);
                return albedo * frame;
            }
