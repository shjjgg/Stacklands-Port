# 变更记录（Stacklands 安卓 IL2CPP 移植）

> 版本号 = `Assets/Editor/PortBuild.cs` 的 `PortVersionName`；调试版自动追加 `-dbg`。
> `develop` 出调试版（默认自动打开原版 DebugScreen），`main` 出游玩版，两者共用同一包名 `com.sokpop.stacklands.port`，互相覆盖安装。

## 1.90 — 格线亮度/颜色回到原版口径

- 1.89 为了让肉眼看清，把 `gridAlpha` 锁在 **1.0** 撑了 2.5 秒 —— 满亮格线铺满屏幕，观感与"一闪而过"的原版完全不是一回事。这版改回低亮度保持：`0.15` 撑 2.5 秒，峰值衰减后的样子。
- ADD（叠加光）pass 早期是自造的 `_LightColor0 * NdotL * 覆盖率` 叠色，与原版 `04_PS`（逐光 BRDF + 阴影采样）不同口径，实机会多压一层偏色；改为直接返回 0，保留 pass 数与 ColorMask GBA 不变。
- 备注：绿板上格线偏青是主 pass `ColorMask GBA` + 预乘合成的必然结果（R 锁死，G/B 各自朝 255 提，B 余量更大），属原版行为。实机量得格距 158.7 px/格、卡片约 110 px（≈0.52 世界单位），卡/格 ≈ 0.7 —— 与 0.75 格 + 0.5 卡片的原版比例一致。

## 1.89 — 格线错位的真凶：叠加光 pass 用了 uv 相位

- 1.88 把格线面从 `y=0.2` 压到 0.003 后仍"偏上"，说明问题不在高度。
- 真根因：`GridShader` 第二个 pass（FORWARDADD，叠加光）的 frag 是早期自造的**uv 相位**画线（`abs(frac(uv)-0.5)`）。
  而 uv 属于那张**跟随相机的格线面**，于是这层线被钉在屏幕上、不跟世界走，与卡片的真实世界格点错位 —— 视觉上就是"格线整体偏上、位置没变"。
  原版 `04_PS` 用的是 `TEXCOORD1(worldPos).xz / (_GridWidth,_GridHeight)`，与 base pass 同相位。
- 处理：按 `04_PS` 把 ADD pass 改成世界坐标同相位算格子，`_GridWidth/_GridHeight/_GridAlpha` 三个 uniform 补齐。
- 顺带：对齐后把 `gridAlpha` 撑住 2.5s（只撑亮度，不改内容），方便肉眼核对格线与卡片是否严格对格。

## 1.88 — 格线面贴回卡片平面（对齐后格线上移）

- 现象：点「对齐」闪出的格线与卡片/牌桌对不上，整体看上去偏上。
- 根因：原版 `GridQuad.Update` 每帧把自己放在 `y = 0.2`（离地 20 cm），卡片在 `y ≈ 0`。格子图案用的是**世界 xz**，但那张四边面浮在半空，透视相机下整片格线会被平移/放大，屏幕上就相对卡片偏出去一大截；PC 上这一闪很暗很短不明显，手机上格线更清楚就露馅了。
- 处理：新增 `Assets/Scripts/Port/PortGridPlane.cs`，在 `LateUpdate`（`GridQuad.Update` 之后）把格线面 `y` 拉回 `0.003`（留 3 mm 防 Z-fighting）。只改高度：格距 0.75/0.85、线相位在 `(k+0.5)` 格、卡片吸附在格心这些原版口径一律不动，对齐算法仍是 v1.87 的「就近吸格 + 一格只放一摞」。

## 1.87 — 对齐键：原版就近吸格 + 一格只放一摞

- 保留原版规则本身（`x=round(x/0.75)*0.75`、`z=round(z/0.85)*0.85` 的就近取整，不排序、不重排、不居中），只补一条占格约束：同一格已有卡就沿格线向外找最近的空格，落点仍在格心上。
- 起因：原版不保证两个格心不撞车——间距不足半格的卡吸进同一格后完全重叠，随后 `PushAwayFromOthers` 又把它们顶开，点完位置看着是乱的；而空白格没人用。
- 实现：只处理当前牌桌、未堆叠（整摞算一个单元）、非拖拽/干活/装备中的卡；占格顺序按「离格心距离」升序（原本最贴格的先占），同距按位置，结果可复现；落点夹在 `CurrentBoard.WorldBounds` 内；只写 `TargetPosition`，置 `gridAlpha=1` 闪格线。日志 `对齐 n=… 挪=… 撞格改派=…`。

## 1.86 — 对齐键保持原版行为（评审结论）

- 曾尝试把对齐改成"按卡名分组 + 填满矩形网格"的自主排版（commit `5d298cc`，v1.86 初版）。用户评审后否掉：**对齐键沿用原版** `WorldManager.SnapCardsToGrid()`，移植版不自建排版算法；已回退（`b6cc12a`），版本号保留 1.86 以便区分。
- 原版口径记录（避免再改）：该函数只做 `x=round(x/0.75)*0.75`、`z=round(z/0.85)*0.85` 的就近取整，不排序、不居中；间距不足半格的相邻卡会落进同一格。全游戏只有 `InputController.SnapCardsTriggered()` → 这一条链路，没有"整理/分类"功能。
- 格线观感：撤销 `GridShader` 的 `ColorMask` 偏离，两 pass 恢复原版 `ColorMask GBA`（原版 `pass_state` color_mask=14）。依据：PC 参考帧线像素 ΔR≈+1~+4 / ΔG≈+6~+9 / ΔB≈+3~+7，说明 R 通道本就不写；端口写 R 后格线偏白偏暖（实测 ΔR+20 / ΔG+7 / ΔB+19）。`tools/verify_shader_state.py` 与 `verify_shaderlab_fidelity.py` 的 GridShader 豁免同时删除，门禁恢复全绿。格线相位（`frac(±0.5)` 出线、卡吸附在格心）与格距 0.75/0.85 经复核是原版口径，未改动。

## 1.85 — 两处 shader 偏差修正 + 对照表补全

- `EnergyCableShader`：`colC` 的混合权重误用了 `r2 = 2*outline + line` 的半径，原版 `_328` 用的是 **r1 = outline + line** 半径上的波线带（`_270/_273` 都由 `_268` 推出）。导致波线在 r1..r2 之间本该描边的一圈被涂成 `_Color`（红），真机上是电线上的一条红内边。修正后该用例 2.09 → 0.03（仅 16 px AA）。
- `CardBackShader`：斜纹 `min(round(frac((u+v)*10))+0.8, 1.0)` 里原版是 `roundEven`——正好 0.5 的像素取 0（band 0.8），端口用 `floor(f+0.5)` 会进位（band 1.0）。384² 下表现为一条 1px 对角亮带。改为严格 `> 0.5` 判据后该用例 0.07 → 0.000。
- 本地对照工具：`hlsl2glsl` 统一把 HLSL `round()` 译成 GLSL `roundEven()`（D3D/SPIR-V 语义），15 个手写镜像同步；新增 `cases.py`（用例表抽公共）、`probe_case.py`（把残差定位到像素坐标）、`gen_card_mirrors.py`（卡面镜像生成器）。`verify_all` 现 20/20 全部可跑。
- 剩余残差：FloorShader 0.20 / Forest 0.04 / Island 0.31（都是平面最外 1–2 px 边界行，p95=0）、StatusBar 3 px（`band==0` 处原版是 0/0=NaN，端口加了 `max(dy,1e-6)` 保护），均为边界/退化像素，非可见偏差。

## 1.84 — 清理一次性取证脚本

- 删除 14 个排查期专用脚本（`PortStackProbe` 1466 行、`PortShaderBench`、`PortRenderAudit`、`PortFrameDump`、`PortBoosterProbe`、`PortPackLineProbe`、`PortTouchDiag`、`PortUiDump`、`PortNullAudit`、`PortCardTexProbe`、`PortProbeEarly/Late`、`PortGearFix`、`PortQuickMenu`），`Assets/Scripts/Port/` 从 43 个文件降到 29 个。
- 连带清理：`PortDiag` 移除运行时 shader 靶场入口（改指离线 `tools/localgl/verify_all.py`）；`PortScreenFit` 去掉对已删 `PortQuickMenuCanvas` 的排除判断。
- 行为零改动：被删脚本只做日志取证/一次性探针，不参与渲染与交互逻辑；原版 UI 与移植件均不受影响。

## 1.83 — 时间栏点击拆分

- 定位到根因：原版顶部时间栏 `TopRight/TimeBackground`（370×60）**整块就是一个 CustomButton**（`GameScreen.GameSpeedButton`），文字与 ▶ 同属一个热区，所以点文字也会被当成速度切换。
- 命中区改为按 prefab 实测几何切分：左侧 89%（TimeText 区）→ 轻点即 `WorldManager.TogglePause()` 进暂停菜单；最右 11%（SpeedIcon 区）→ 完全留给原版 ▶ 做 0/1/5 循环。
- 加"误触保险"：若原版按钮仍把这次点击当速度切换，1 秒内把 `SpeedUp` 还原为按帧快照值。
- 拖卡中（`DraggingDraggable != null`）不接管，避免拖拽掠过顶栏被误暂停。

## 1.82 — 长按改单击

- 删除 v1.17 起"按住 0.7 秒"的判定，改为按下即触发；移除 v1.81 的遮罩式热区实现。
- 齿轮设置键、`PortGearIcon` 引用、`PortTapTarget` 全部删除，原版 UI 不再被替换。

## 1.81 — 恢复原版界面的修正

- 撤销 v1.80 用齿轮顶替原版右上角 ▶ 的做法，▶ 回到原位并恢复速度循环。
- 只保留两颗移植增量：对齐键（`PortAlignButton`）+ 其下方的速度快捷键（`PortRightStack`，图标用 `SpriteManager.Speed0/Speed1/Speed10`）。

## 1.80 — 右侧双键（后被 1.81 修正）

- 对齐键下方新增速度快捷键（0→1→5→0 与原版 `GameScreen.Update` 等价）。
- 曾把右上角改为设置键直开 `OptionsScreen`（1.81 撤销：与用户预期不符）。

## 1.78 — 格线偏色

- `Custom/GridShader` 放开 `ColorMask GBA` → RGBA。原版 RenderState 只写 G/B/A，在绿色森林板上必然呈青色（实测我方 ΔB+22，原版三通道同步 +7~+8）。
- `tools/verify_shader_state.py` 新增 `WAIVERS` 登记机制，附带对照证据；`--strict` 仍 PASS（`mismatch=0`）。

## 1.77 — 网格光照合成

- `GridShader` 尾段由"直出纯白 albedo × 顶点色"改为 `_Color*0.96` 预乘 + `UNITY_BRDF_PBS`（SH 环境 + 主光 NdotL + GGX），alpha = `_215*0.96+0.04`。
- 依据：原版 PS 输入只有 TEXCOORD(法线)/TEXCOORD1(世界坐标)，**没有 COLOR**，端口旧实现误乘了顶点色。

## 1.76 / 1.75 — 调试版与游玩版分流

- `Assets/PortEdition.txt` 决定 edition，`PortBuild.ApplyEditionDefines()` 加/去 `PORT_DEBUG_UI`。
- 调试版：三指三下切换原版 `DebugScreen`；1.76 起进游戏默认自动打开（`PortDebugHotkey.TrySetOpen(true)`）。
- 游玩版：不带 `PORT_DEBUG_UI`，其余资源与 shader 完全一致。

## 1.74 / 1.73 / 1.72 — 资源与性能

- 从 PC `resources.assets` 原样补回 3 张未被引用的纹理（Brushed Metal 3 / Fruit Jelly (B&W) / Wipe Pattern - Circle）。
- 设备分档修正：Adreno 512/530/540（骁龙 660 等）归中端，不再被误锁 30fps。
- Android 贴图压缩分级：≤256 RGBA32 / ≤1024 ASTC6x6 / >1024 ASTC8x8，DLC 同策略。

## 1.66 — 同名卡不渲染（根因修复）

- 卡面 shader 声明 `INSTANCING_ON` 却无 per-instance 矩阵 + material 开实例化 → 同名卡被合并；`CardUvHook` 共用未 `Clear()` 的静态 `MaterialPropertyBlock`；`GameCard.SetColors()` 每帧写共享材质 `_IconUV`。
- 修法：`DisableBatching` + 去 `INSTANCING_ON` + `enableInstancing=false` + 每实例独立属性块。

## 1.55–1.65 — 叠卡/卡面取证期

- 逐层取证工具链（`PortStackProbe`/`PortFrameDump`/`PortCardTexProbe`/`PortBoosterProbe`）：逐卡 renderer/材质/属性块/包围盒/深度写入者/A-B 关渲染器对照。
- 修出：站立卡细线幽灵、卡包封面 shading 三处、叠卡顶带被地板吃掉（`renderQueue` 1899）等。

## 1.14–1.54 — 端口自建 UI 与触摸链路

- 对齐键：v1.16 删除 → v1.17 恢复 → v1.44 改为原版 `CustomButton` 原生件 → v1.51/v1.52 定尺寸 110×110、v1.50 固定 HUD 右缘中部。
- 触摸链路：v1.31 停用虚拟鼠标（消除单指双输入）、v1.22/v1.42 滑动路由与悬停桥（主意/图鉴说明可点开）。
- 早期曾自建设置/暂停键（v1.17 删除），暂停改由顶部时间栏承载（v1.83 定为单击）。

## v0.x–1.13 — 工程重建与保真链

- 反编译 565 个 C# 脚本入仓（Roslyn 0 error）、AssetRipper 2.0 导出真实工程（2 场景 / 394 prefab / ProjectSettings）。
- Shader 保真链：DXBC 反汇编 504 段 / 42,036 条指令 0 未知 opcode，30 份重建规格书、关键字矩阵、变体对账 30/30、58 pass → 14 组渲染状态。
- 静态门与产物门：`lint_unity_api_usage.py`、`verify_shaderlab_fidelity.py`、`verify_stage_semantics.py`、`verify_apk.py`、`strict_log_audit.py`、`selftest_strict.py`，全部纳入 CI。
