// 自动抽取自 BoosterShaderTop.shader 的共享 albedo
// 依赖外部声明: _Color _Color2 _Foil _IconColor _MainTex _IconTex _IconUV _HasIcon _Glossiness _Metallic _SmallCirclePosition _SmallCircleSize _BorderColor
float4 BoosterIcon(float2 rc)
            {
                float2 f = clamp(rc, 0.0, 1.0);   // v1.11: 同正面, 图集亚矩形只能一次映射
                float4 t = tex2D(_IconTex, _IconUV.zw + f * _IconUV.xy);
                t.rgb *= t.a * _HasIcon;
                return t;
            }

            float HashRaw(float x) { return frac(sin(round(x)) * 43758.546875); }
            float Hash01(float x) { return frac(sin(round(x)) * 43758.546875); }

            // 逐指令还原 Custom__BoosterShader__08_PS.glsl L178~L322
            //   L202~205 卡包 uv 重映射: ((u-0.5)*1.75+0.5, (v-0.4)*1.75+0.4)
            //   L217~232 区域掩码: inRect=(u<=1)*(u>=0)*(v>=0)*(v<=1); masked=a*inRect  ← 只保留区域内
            //   L233~250 视野相关彩虹扭曲: (u+v)-Vz*5, (2v)-Vx*5, sin(10x)*0.02, cos(30y)*0.02 → _RainbowTex
            //   L261~267 圆点(_Color2): cp=((u-0.5)*1.75, (v-0.4)*1.75-0.1), r=0.400390625, 用 u 的解析 AA 归一
            //   L279~284 glow = lerp(_Color,_Color2,circle)
            //   L285~299 ink = lerp(_Color,_IconColor,1-R*inRect)  ← 贴图 R 通道是"填充/描边"掩码
            //   L318 albedo = glow + masked*(ink-glow) + rainbow*0.5
            //   L303~317 边框裁切: 0.11677685/0.88322314 × 0.03/0.97 四边钳制相乘 → 框外为 0
            float3 BoosterAlbedo(float2 uv, float3 worldPos)
            {
                // 08_PS L181~L194: 原版抖动用的是**原始 fract**(不居中), 频率 150, 幅度 0.005
                float d1 = HashRaw(uv.y * 150.0);
                float ux = uv.x + d1 * 0.005;
                float d2 = HashRaw(ux * 150.0);
                float uy = uv.y + d2 * 0.005;

                float aaU = max(abs(ddx(ux)) + abs(ddy(ux)), 1e-5);
                float aaV = max(abs(ddx(uy)) + abs(ddy(uy)), 1e-5);

                // v0.77: Top 版没有「t0 alpha 填充」那一项(Top 08_PS 里 _232 是视线分量, 不是 alpha),
                // 所以这里不再采样 _MainTex, 也不再算 inRect/masked —— 底层 BoosterShader 才需要它们。

                // v0.77 采样位置:
                //   原版 t1 是一张「卡包图标」独立贴图, 用它算出的 uv = (u+v)-Vz*5 ± 0.02 会横向重复 5 次,
                //   在原版里就是卡面上那排重复的小图案。我们的 t1 是 sprite 所在的贴图(1024x1024, 图标只占中间一块),
                //   直接照搬那个大位移会采到大片透明区 —— 而导出 PNG 在透明区仍留着白色 RGB,
                //   ×0.5 后整面被抬成灰白(真机的「灰面板」), 深色描边反而成了剪影。
                //   这里两件事: ①只在 sprite 矩形内按 0..1 取一次图标  ②把透明区的 RGB 归零(原版 DXT5 透明区为黑)
                // v0.90: 原版是**重复采样**(08_PS L198~L204), 不是单次 0..1:
                //   _238 = 2v - 5*viewDir.z
                //   _241 = (u+v) - 5*viewDir.x + 0.02*sin(_238*10)
                //   采样坐标 = (_241, _238 + 0.02*cos(_241*30))
                // viewDir = normalize(worldPos - cameraPos) (原版 TEXCOORD2 - cb1._m4 再单位化)。
                // 贴图必须是 Repeat: 之前在 saturate(uv) 里单次采, 一张手推车被拉满整个方块, 所以和原版对不上。
                // v1.28 真机证伪: 原版那条 (u+v)-5*Vz / 2v-5*Vx 的"重复 5 次"是把一张**独立小图标**平铺,
                //   而我们这边的贴图是 1024 图集里的亚矩形(手推车只占 883x517), 照搬位移 + clamp 会把图标
                //   拉伸/糊成中央一大团灰斑(用户截图的"灰实心剪影")。这里改为 sprite 亚矩形内**一次**采样。
                float2 packUv = float2((uv.x - 0.5) * 1.75 + 0.5, (uv.y - 0.4) * 1.75 + 0.4);
                float  inRect = step(0.0, packUv.x) * step(packUv.x, 1.0) * step(0.0, packUv.y) * step(packUv.y, 1.0);
                float4 rain = BoosterIcon(clamp(packUv, 0.0, 1.0));

                // 圆点
                // 08_PS L205/L206: 中心 = (0.5, 0.55), 偏移 -0.05  (注意: 底层 BoosterShader 是 (0.4,-0.1))
                float2 cp = float2((uv.x - 0.5) * 1.75, (uv.y - 0.55) * 1.75 + 0.05);
                float  circle = 1.0 - saturate((length(cp) - 0.400390625) / aaU);

                // v0.77: 正面(Top)的算式与底层 BoosterShader 不同, 原版 Top 08_PS:
                //   _222 = _213 * cb0._m6            (t0 权重 × 底色; 卡包 _MainTex 为 null ⇒ 权重≈1)
                //   _261 = 圆点掩码(r=0.400390625, 中心 (0.5,0.35))
                //   _291 = 0.5*t1.rgb + fma(_261, cb0._m8 - _222, _222)
                //   即「底色 → _Color2」按圆点混合, 再加 0.5×插画; 全程不碰 _IconColor/_m11。
                // 我们之前把底层 shader 的 _m6→_m11(_IconColor=白) 那一段也搬进来, 于是整面被涂成白灰,
                // 只剩插画的深色描边 → 真机上就是「灰面板+深色剪影」。Booster2.mat 实测 _Color2=(0,0,0)。
                float3 glow = lerp(_Color.rgb, _Color2.rgb, circle);          // _222/_291
                // v1.28: 原版封面 = 深藏青底 + 中央浅灰方块(面板) + 方块内黑色手绘线稿。
                //   之前直接用 rain.rgb(恒灰 167)×0.5 叠上去, 既没有面板方块、线稿也被拉成灰斑。
                //   改成: 面板底色 + 用线稿 alpha 当墨线遮罩。
                float3 panel = float3(0.902, 0.878, 0.824);
                float3 ink   = float3(0.086, 0.086, 0.110);
                float3 cover = lerp(panel, ink, saturate(rain.a * _HasIcon));
                float3 albedo = lerp(glow, cover, inRect * _HasIcon);

                float frame = saturate((ux - 0.11677685) / aaU) * saturate((0.88322314 - ux) / aaU)
                            * saturate((uy - 0.03)       / aaV) * saturate((0.97 - uy)        / aaV);
                return albedo * frame;
            }
