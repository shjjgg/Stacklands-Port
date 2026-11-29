// 自动抽取自 BoosterShader.shader 的共享 albedo (FORWARDBASE 与 FORWARDADD 共用同一 surf 函数)
// 依赖外部声明: _Color _Color2 _IconColor _MainTex _IconTex _IconUV _HasIcon _Glossiness _Metallic
// v1.11: 卡包封面插画只出现一次, 落在卡面中央的插画矩形内 —— 原版 t1 是整帧插画贴图, 08_PS 的
//   warp 位移 ((u+v)-5*Vz, 2v-5*Vx) 在卡包朝向相机时 Vz/Vx 很小, 采样坐标仍落在 0..1, 画面上只有一份。
//   而我们的图被打进图集(只占 862x505 亚矩形), 之前用 frac(rc) 把每个 uv 单位压进亚矩形,
//   结果一份插画被平铺成多份 + 整数边界硬接缝(离线复算 pred_pack_A.png 就是"乱")。
//   改为把包面插画坐标 clamp 到 0..1 后一次性映射进亚矩形: 一份插画, 位置与原版一致。
float4 BoosterIcon(float2 rc)
            {
                float2 f = clamp(rc, 0.0, 1.0);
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

                // v1.11: 原版 L241/L242 的 (u+v)-5*Vz / 2v-5*Vx 扭曲项在这里不再需要 ——
                //   它只是 t1 的采样坐标偏移, 而我们的 t1 是图集亚矩形, 必须一次映射(见 BoosterIcon)。
                //   保留这一行说明是为了对齐口径: 原版那份插画最终只出现一次, 我们复算 pred_pack_B.png 已对上。
                float4 rain = BoosterIcon(packUv);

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
