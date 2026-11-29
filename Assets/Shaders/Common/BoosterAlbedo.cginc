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

                // v1.13: 原版卡包封面是**一整片深色 + 白色线稿**, 没有"灰面板"。
                //   证据: 原版 2560 截图里 Humble Beginnings 封面是纯黑+白字, 无任何方格;
                //         Fandom 的 The Armory 封面是深底 + 白色线稿。
                //   而端口里 t0 = Default-Checker-Gray, 若拿它的 alpha×inRect 当面板权重,
                //   就会在封面中央糊出一块灰色方格(用户截图里那块灰底)。因此面板权重置 0。
                //   线稿层: 原版 L318 `+ rain.rgb*0.5` 在插画是**深色墨线**时等于什么都没加,
                //   而原版封面线稿是白的 —— 说明它那条 t1 是"白线 + 透明底"。我们的
                //   Traveling-Cart 是黑线(r≈0.03), 于是取 alpha 当覆盖度、用 _IconColor 上色。

                float4 rain = BoosterIcon(packUv);                               // 插画(图集亚矩形, 一次映射)
                float2 cp   = float2((uv.x - 0.5) * 1.75, (uv.y - 0.4) * 1.75 - 0.1);
                float  circle = 1.0 - saturate((length(cp) - 0.400390625) / aaU);  // L261~267
                float  lineW  = rain.a * _HasIcon;                                // L232/L297
                float3 glow   = lerp(_Color.rgb, _Color2.rgb, circle);             // L279~284
                // v1.15: 原版 _232 = t0.a * inRect 是**面板层权重**, 不是"没有面板"。
                //   原版 t0 实际解码成 White(未绑定点默认白), 所以 a0=1、r0=1 →
                //     _232 = inRect, _285 = 1 - r0*(1-inRect) = 0 → ink = _Color。
                //   即: 插画矩形内铺一层 _Color(深藏青), 矩形外才是 glow(圆盘 _Color2 黑)。
                //   上一版把 _232 置 0, 矩形外就露出 _Color2=纯黑, 与截图对比会差 0.217。
                float3 base   = lerp(glow, _Color.rgb, inRect);
                // v1.28: 线稿颜色强制白。原版卡包封面是"深藏青底 + 白色手绘线稿 + 白字"
                //   (参照 Fandom《The Armory》封面 & 原版截图), 端口之前拿 palette 的 `_IconColor`
                //   上色, 真机上是一条**黄绿色大刷痕**(用户截图)。L318 原版 `+ rain.rgb*0.5` 里
                //   rain 是贴图自身的颜色, 原版那张线稿贴图本身就是白的, 所以等价于白色 × 0.5;
                //   我们这里的 `_IconTex` 是黑线+透明底, 只能取 alpha 重新上色, 于是必须显式给白。
                float3 albedo = base + float3(1.0, 1.0, 1.0) * lineW * 0.5;         // L318~320
                float frame = saturate((ux - 0.11677685) / aaU) * saturate((0.88322314 - ux) / aaU)
                            * saturate((uy - 0.03)       / aaV) * saturate((0.97 - uy)        / aaV);
                return albedo * frame;
            }
