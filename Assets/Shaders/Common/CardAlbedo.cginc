// 卡面 albedo 共享实现(FORWARDBASE 与 FORWARDADD 用同一份, 对齐 glsl_hifi/Custom__CardShaderTest__16_PS.glsl)
// 依赖外部声明: _Color _Color2 _IconColor _BorderColor _IconTex _MainTex _SecondaryTex(未用)
//               _RainbowTex _DamagedTex _IconUV _FlipIcon _Foil _Damaged _ShineStrength
//               _SparkleIntensity _HasSecondaryIcon _IsChest _HasOutputDir
float3 CardAlbedo(float2 uv, float3 worldPos)
{
    float3 viewDir = normalize(UnityWorldSpaceViewDir(worldPos));
// ==== 逐指令对齐 shader_extract/glsl_hifi/Custom__CardShaderTest__16_PS.glsl ====
                // _208/_215: uv 两次哈希抖动(幅度 0.005, 原始 fract 不居中)
                float j1 = frac(sin(round(uv.y * 150.0)) * 43758.546875);
                float jx = uv.x + j1 * 0.005;
                float j2 = frac(sin(round(jx * 150.0)) * 43758.546875);
                float jy = uv.y + j2 * 0.005;
                float aaU = max(abs(ddx(jx)) + abs(ddy(jx)), 1e-5);   // _224
                float aaV = max(abs(ddx(jy)) + abs(ddy(jy)), 1e-5);   // _225

                // _234/_236: cb0._m19 = (_HasSecondaryIcon, _IsChest)
                float hsi     = (_HasSecondaryIcon > 0.5) ? 1.0 : 0.0;
                float isChest = (_IsChest > 0.5) ? 1.0 : 0.0;
                // _239/_241: pivot 0.45/0.5/0.55, zoom 1.75/2.0
                float pivot = (isChest > 0.5) ? ((hsi > 0.5) ? 0.55 : 0.5) : ((hsi > 0.5) ? 0.5 : 0.45);
                float zoom  = (hsi > 0.5 || isChest > 0.5) ? 2.0 : 1.75;

                // _245/_246: 图标 uv, X 恒镜像
                // 原版 _226/_227 = 1.0 - TEXCOORD.xy (**未加抖动**), jx/jy 只用于 _208/_215 的损坏贴图采样
                float2 iconUv = float2((1.0 - uv.x - 0.5) * zoom + 0.5,
                                       (1.0 - uv.y - pivot) * zoom + pivot);
                if (_FlipIcon > 0.5) iconUv.x = 1.0 - iconUv.x;
                // _255/_256/_272: 区域内权重(超出 [0,1] 即整体失效)
                float inX  = step(0.0, iconUv.x) * step(iconUv.x, 1.0);
                float inXY = inX * step(0.0, iconUv.y) * step(iconUv.y, 1.0);
                float k272 = 1.0 - inXY;

                // _262/_268: 两张贴图都采在 iconUv 上。
                // v1.10 槽位修正: 原版 t0 是 _IconTex(卡图), 不是 _MainTex ——
                //   GameCard.SetColors() 只把 IconRenderer.sprite.texture 塞进 _IconTex,
                //   _MainTex 从头到尾没人绑(CardFront 里是 None, shader 默认 white),
                //   所以 t0 若是 _MainTex, 所有卡面插画都会变成白方块(截图里的浆果灌木就是这个)。
                //   t1 则是 _SecondaryTex(箱/磁铁的第二个小图标), 由 _HasSecondaryIcon 门控。
                float2 clampUv = clamp(iconUv, 0.0, 1.0);
                float2 artUv = clampUv * _IconUV.xy + _IconUV.zw;   // 端口扩展: 图集矩形
                float4 s0 = tex2D(_IconTex, artUv);
                float4 s1 = tex2D(_SecondaryTex, clampUv);

                // _276/_280: 两张图的覆盖权重。
                // v1.14: 原版 t0 是白底不透明稿, 它的 a 恒为 1, 所以 _276 = _272*1 = inXY;
                //   直接把 a 拿来乘是**照抄了原版的写法却换了输入约定**: 我们的 PNG 透明区 a=0,
                //   于是整个插画区都不铺纸色(paper), 底色直接落到 topC(光环/纯白) —— 真机上表现为
                //   卡面大面积发白。覆盖度应按 inXY(矩形内即覆盖), 透明只影响墨色深浅(tone0)。
                float w0 = inXY;
                float w1 = s1.a * inXY;

                // _313/_316: 时间闪烁门(1% 占空比)
                float shim = (frac((_Time.z * 2.0 + uv.x + uv.y) * 0.02) >= 0.99) ? 1.0 : 0.0;
                // _321/_322: cb0._m15 = (_Foil, _Damaged)
                float foilOn = (_Foil > 0.5) ? 1.0 : 0.0;
                float dmgOn  = (_Damaged != 0.0) ? 1.0 : 0.0;
                // _333.._335: 底色, 闪烁时加 cb0._m18.y
                float3 baseCol = _Color.rgb + foilOn * shim * _ShineStrength;

                // _336.._359: 半径 0.400390625 的软环 → _Color2
                // v1.13: 原版 _336=_244 / _337=_246-0.5, 而 _246 是**带 +pivot 的插画 uv**,
                //   所以光环圆心落在插画坐标 (0.5,0.5) 上。端口漏了 +pivot, 圆心被抬到 0.95 →
                //   真机上那圈浅色圆盘整体偏上(用户截图里浆果卡上方那个圆)。
                float2 ringP = float2((1.0 - uv.x - 0.5) * zoom,
                                      (1.0 - uv.y - pivot) * zoom + pivot - 0.5);
                float  ringD = (hsi > 0.5) ? max(abs(ringP.y), abs(ringP.x)) : length(ringP);
                float  ring  = 1.0 - saturate((ringD - 0.400390625) / aaU);
                float3 halo  = lerp(baseCol, _Color2.rgb, ring);      // _354.._359

                // _361: y>=0.2 处换成 _Color2 的实心带(硬边界, 不是平滑带)
                float  topW = (jy >= 0.2) ? 0.0 : 1.0;
                float3 topC = lerp(halo, _Color2.rgb, topW);          // _362.._367

                // _368/_383: 卡底纸色 = lerp(_Color,_IconColor, 1-t0.r*…) 再按 t0.a 混到 topC
                // v1.12: 我们的卡图是"透明底 + 描边"的 PNG, 而原版那张 t0 是**白底不透明**的灰度稿:
                //   原版 1-r 在透明区(r 读到 0)会被当成"实心墨", 于是整块插画区被涂成一片墨色 ——
                //   硬币卡成了纯黑圆盘、浆果灌木成了一团白斑, 就是这个原因。
                //   修法: 透明处(a=0)按纸色处理, 即 tone = lerp(1, r, a)。不透明像素(a=1)与原来逐位等价。
                float  tone0 = lerp(1.0, s0.r, s0.a);
                float3 paper = lerp(_Color.rgb, _IconColor.rgb, 1.0 - tone0 * (1.0 - k272));
                float3 c1    = lerp(topC, paper, w0);

                // _388/_389/_399: 两个标志都为 0 时不叠第二张图
                float  both0 = (hsi == 0.0 && isChest == 0.0) ? 1.0 : 0.0;
                float  tone1 = lerp(1.0, s1.r, s1.a);                  // v1.12 同上
                float3 ink   = lerp(_Color.rgb, _IconColor.rgb, 1.0 - tone1 * (1.0 - k272));
                float3 c2    = (both0 > 0.5) ? c1 : lerp(c1, ink, w1);

                // _483/_484: 闪膜(仅 _Foil>0.5), 加法叠 cb0._m18.x
                if (foilOn > 0.5)
                {
                    float wobA = jx + jy - viewDir.x * 5.0;
                    float wobB = jy * 2.0 - viewDir.z * 5.0;
                    float rwX  = wobA + sin(wobB * 10.0) * 0.02;
                    float2 rw  = float2(rwX, wobB + cos(rwX * 30.0) * 0.02);
                    c2 += tex2D(_RainbowTex, rw).rgb * _SparkleIntensity;
                }

                // _403.._435: 内框 0.11677685/0.88322317 × 0.03/0.97, 且挖掉 0.19~0.21 的顶带
                float b1    = saturate((jy - (0.19 - aaV * 0.5)) / aaV);
                float b2    = 1.0 - saturate((jy - (0.21 - aaV * 0.5)) / aaV);
                float inner = saturate((jx - 0.11677685) / aaU) * saturate((0.88322317 - jx) / aaU)
                            * saturate((jy - 0.03) / aaV) * saturate((0.97 - jy) / aaV);
                float frame = inner * (1.0 - b1 * b2);
                // _486.._488: 框外露出 cb0._m10 = _BorderColor(CardFront 实测 (0,0,0))
                float3 albedo = lerp(_BorderColor.rgb, c2, frame);

                // _503.._512: 破损, 门控 cb0._m15.y; 边啃 + 压暗 0.4
                if (dmgOn > 0.5)
                {
                    float tA = jy * 10.0;
                    float tB = jx * 10.0;
                    float sA = sin(tA) * (abs(frac(tA) * 2.0 - 1.0) - 0.5);
                    float sB = sin(tB) * (abs(frac(tB) * 2.0 - 1.0) - 0.5);
                    float uxA = jx + sA * 0.02;
                    float uyA = jy + sB * 0.02;
                    float mxA = saturate((uxA - 0.0897768512) / aaU) * saturate((0.9102231264 - uxA) / aaU);
                    float myA = saturate((uyA - 0.003) / aaV) * saturate((0.9969999790 - uyA) / aaV);
                    if (mxA * myA - 0.1 < 0.0) discard;
                    float dmgMask = (tex2D(_DamagedTex, float2(uxA, uyA)).a >= 0.5) ? 1.0 : 0.0;
                    albedo *= (1.0 - 0.4 * dmgMask);
                }

    return albedo;
}
