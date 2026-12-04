# Shader 数值等价判定（自动）

口径: 对 `insn_diff.json` 里已配对的语句, 两侧表达式用 sympy 解析后
先 `expand/simplify` 判严格等价, 再 400 个随机点采样算 max|diff|;
`<1e-4` 记数值一致, 其余记差异。含贴图采样/导数/位运算的判 UNKNOWN。

## 汇总

| 结论 | 条数 |
|---|---:|
| 等价 | 0 |
| 数值一致 | 0 |
| 差异 | 0 |
| UNKNOWN | 571 |

## 人工配对表（严格判定：两侧符号同名，无任何猜测）

| 结论 | 条数 |
|---|---:|
| 等价 | 8 |
| 数值一致 | 0 |
| 差异 | 0 |
| UNKNOWN | 0 |

| Shader | 表达式 | 结论 | max\|diff\| |
|---|---|---|---:|
| BoosterShader | w 图标灰阶权重 | 等价 | 0 |
| BoosterShader | inRect 矩形内掩码 | 等价 | 0 |
| BoosterShader | packUv.x 图坐标重映射 | 等价 | 0 |
| BoosterShader | packUv.y 图坐标重映射 | 等价 | 0 |
| BoosterShader | 圆盘 T | 等价 | 0 |
| BoosterShader | 末乘 0.96*(1-_Foil) | 等价 | 0 |
| BoosterShader | 边框 frame 上边 | 等价 | 0 |
| BoosterShader | 边框 frame 右边 | 等价 | 0 |

## 逐 shader（自动形状配对，仅作工单线索，不作结论）

> 说明：原版是寄存器 SSA（`_NNN`），端口是命名局部量，两侧符号体系不同；
> 因此自动配对无法安全绑定，本表可比条数为 0，其“等价/差异”列恒为 0，不代表通过。

| Shader | 语句 | 1:1 | 近似 | 缺 | 等价 | 数值一致 | 差异 | UNKNOWN |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| ArrowSdfShader | 26 | 7 | 6 | 13 | 0 | 0 | 0 | 9 |
| BoosterShader | 61 | 6 | 11 | 44 | 0 | 0 | 0 | 18 |
| BoosterShaderTop | 60 | 6 | 11 | 43 | 0 | 0 | 0 | 17 |
| CardBackShader | 55 | 7 | 9 | 39 | 0 | 0 | 0 | 17 |
| CardShaderTest | 76 | 7 | 13 | 56 | 0 | 0 | 0 | 22 |
| ConflictOutlineSdfShader | 26 | 7 | 6 | 13 | 0 | 0 | 0 | 14 |
| ConveyorArrowShader | 24 | 6 | 5 | 13 | 0 | 0 | 0 | 8 |
| EnergyCableShader | 37 | 10 | 17 | 10 | 0 | 0 | 0 | 22 |
| FloorShader | 37 | 9 | 16 | 12 | 0 | 0 | 0 | 20 |
| FloorShaderForest | 30 | 8 | 11 | 11 | 0 | 0 | 0 | 16 |
| FloorShaderIsland | 44 | 12 | 20 | 12 | 0 | 0 | 0 | 25 |
| GenericCardShader | 50 | 7 | 15 | 28 | 0 | 0 | 0 | 26 |
| GridShader | 40 | 8 | 12 | 20 | 0 | 0 | 0 | 19 |
| SewerPipeShader | 30 | 11 | 5 | 14 | 0 | 0 | 0 | 9 |
| SpiritImageEffect | 3 | 0 | 2 | 1 | 0 | 0 | 0 | 3 |
| SpiritTransitionEffect | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| StatusBar | 53 | 11 | 16 | 26 | 0 | 0 | 0 | 26 |
| SuperSampled Texture | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| TransportArrowMainlandShader | 32 | 14 | 10 | 8 | 0 | 0 | 0 | 14 |
| TransportArrowShader | 34 | 11 | 7 | 16 | 0 | 0 | 0 | 17 |

## 差异明细

无。
