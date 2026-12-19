// PortBuildWebGL.cs — WebGL(网页) 构建胶水 (仅编辑器; 与 Android 的 PortBuild.cs 并列)
//
// CI: GameCI unity-builder targetPlatform=WebGL → `-buildTarget WebGL -executeMethod PortBuildWebGL.StrictBuild`
// 产出: builds/webgl/ (index.html + Build/ + StreamingAssets/dlc_webgl/)
//
// 网页运行期(见 Assets/Scripts/Port/PortMobileGate.cs + Assets/Plugins/WebGL/PortMobileProbe.jslib):
//   · 手机浏览器 → 套用手机补丁(触屏桥 / 对齐键 / 速度键 / 时间栏轻点暂停 / 降画质 …)
//   · 电脑浏览器 → 原版 PC 口径(原版键盘按键 WASD/空格/1-2-3/Esc/E/V/Tab/Q/Backspace + 鼠标悬停), 不叠加手机补丁
//
// 退出码同 PortBuild: 0 成功 / 2 前置不满足 / 3 严格设置校验失败 / 4 构建结果不合格
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

public static class PortBuildWebGL
{
    private const string BaselineUnityVersion = "2022.3.4f1";
    private const string CompanyName = "sokpop";
    private const string ProductName = "Stacklands";
    private const string OutputDir = "builds/webgl";
    // DLC 的 WebGL 版 bundle 先打到这里(BuildPlayer 会把 StreamingAssets 拷进产物), 构建完再删
    private const string WebDlcOutDir = "Assets/StreamingAssets/dlc_webgl";
    private const string MobileProbeJsLib = "Assets/Plugins/WebGL/PortMobileProbe.jslib";
    private const string DebugUiDefine = "PORT_DEBUG_UI";

    private static readonly string[] RequiredScenes =
    {
        "Assets/SokpopIntro/IntroScene.unity",
        "Assets/Scenes/SampleScene.unity",
    };

    // ---- 入口 ----

    /// 严格模式入口: 全部门必过。
    public static void StrictBuild()
    {
        Environment.SetEnvironmentVariable("STRICT", "1");
        PerformWebGLBuild();
    }

    public static void PerformWebGLBuild()
    {
        var strict = Env("STRICT", "1") == "1";
        var isDevelopment = Env("BUILD_TYPE", "Release") == "Debug";
        // 网页版默认出「用户版」(play): 不编 PORT_DEBUG_UI, 不带调试面板。
        var isDebugUi = Env("WEBGL_EDITION", "play").ToLowerInvariant().StartsWith("debug");

        Debug.Log($"[PortBuildWebGL] mode={(strict ? "STRICT" : "normal")} edition={(isDebugUi ? "debug" : "play")} " +
                  $"dev={isDevelopment} output={OutputDir} unity={Application.unityVersion}");

        // ---- 门 1: 前置 (引擎版本 / 场景 / IL2CPP 保留配置 / 依赖清单 / 手机探测 jslib) ----
        RequireBaselineEngine(strict);
        var scenes = ResolveScenes(strict);
        ValidateScenesExist(scenes, strict);
        if (!File.Exists("Assets/Plugins/link.xml"))
        {
            Debug.LogError("[PortBuildWebGL] 缺少 Assets/Plugins/link.xml, IL2CPP 裁剪会误删反射入口");
            if (strict) { EditorApplication.Exit(2); return; }
        }
        if (!File.Exists("Packages/manifest.json") || new FileInfo("Packages/manifest.json").Length == 0)
        {
            Debug.LogError("[PortBuildWebGL] 缺少/空的 Packages/manifest.json, 依赖不可复现");
            if (strict) { EditorApplication.Exit(2); return; }
        }
        if (!File.Exists(MobileProbeJsLib))
        {
            Debug.LogError("[PortBuildWebGL] 缺少 " + MobileProbeJsLib + " (手机浏览器检测; 丢了 = 网页在手机上不会套手机补丁)");
            if (strict) { EditorApplication.Exit(2); return; }
        }

        // ---- 门 2: PlayerSettings ----
        ApplyPlayerSettings(isDevelopment, isDebugUi);

        // ---- 门 3: 回读 + Shader 全量编译检查 (WebGL / GLSL ES 3.0 口径) ----
        if (strict)
        {
            VerifyAppliedSettings();
            ScanShaderMessages();
        }

        // ---- 门 3.5: 内容自愈 (TMP 图集 / 图标精灵表), 与 Android 构建同口径 ----
        try { Debug.Log(StacklandsPort.EditorTools.PortFontFix.FixAll(false)); }
        catch (Exception e) { Debug.LogWarning("[PortBuildWebGL] PortFontFix 异常: " + e.Message); }
        try { StacklandsPort.EditorTools.PortIconAsset.Build(); }
        catch (Exception e) { Debug.LogWarning("[PortBuildWebGL] PortIconAsset 异常: " + e.Message); }

        // ---- 门 3.6: DLC bundle 用 WebGL 目标重打 (PC/Android 的 DXT/ASTC 不能给网页用) ----
        bool dlcOk = false;
        try { dlcOk = PortDlcBundle.BuildAllTarget(false, BuildTarget.WebGL, WebDlcOutDir); }
        catch (Exception e) { Debug.LogError("[PortBuildWebGL] DLC 重打包异常: " + e); }
        if (!dlcOk) Debug.LogError("[PortBuildWebGL] DLC 重打包失败, 本次网页包 DLC 不可用");

        // ---- 门 4: 构建 ----
        try { if (Directory.Exists(OutputDir)) Directory.Delete(OutputDir, true); } catch { }
        var outParent = Path.GetDirectoryName(OutputDir);
        if (!string.IsNullOrEmpty(outParent)) Directory.CreateDirectory(outParent);

        var buildOptions = BuildOptions.DetailedBuildReport;
        if (strict) buildOptions |= BuildOptions.StrictMode;
        if (isDevelopment) buildOptions |= BuildOptions.Development;

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = OutputDir,
            target = BuildTarget.WebGL,
            options = buildOptions,
        });

        var summary = report.summary;
        Debug.Log($"[PortBuildWebGL] result={summary.result} scenes={scenes.Length} output={summary.outputPath} " +
                  $"size={summary.totalSize}B errors={summary.totalErrors} warnings={summary.totalWarnings} time={summary.totalTime}");

        // 临时 DLC 源已随 BuildPlayer 拷进 builds/webgl/StreamingAssets, 删掉不污染工作区
        try { if (Directory.Exists(WebDlcOutDir)) Directory.Delete(WebDlcOutDir, true); } catch { }
        try { AssetDatabase.Refresh(); } catch { }

        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[PortBuildWebGL] 构建失败: {summary.result} (退出码 4)");
            EditorApplication.Exit(4);
            return;
        }
        if (summary.totalErrors > 0)
        {
            Debug.LogError($"[PortBuildWebGL] 构建报错计数 {summary.totalErrors} > 0 (退出码 4)");
            EditorApplication.Exit(4);
            return;
        }
        if (strict)
        {
            VerifyBuildArtifact();
            return;   // VerifyBuildArtifact 内部 Exit
        }

        Debug.Log("[PortBuildWebGL] OK: 全部门通过");
        EditorApplication.Exit(0);
    }

    // ---- 门 1 ----

    private static void RequireBaselineEngine(bool strict)
    {
        var ver = Application.unityVersion;
        if (ver == BaselineUnityVersion) return;
        Debug.LogError($"[PortBuildWebGL] 引擎版本 {ver} 与基线 {BaselineUnityVersion} 不一致");
        if (strict) { EditorApplication.Exit(2); return; }
    }

    private static string[] ResolveScenes(bool strict)
    {
        var enabled = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();
        if (!strict)
            return enabled.Length >= RequiredScenes.Length ? enabled : RequiredScenes;

        var missing = RequiredScenes.Where(r => !enabled.Contains(r)).ToList();
        if (missing.Count > 0)
        {
            foreach (var p in missing) Debug.LogError("[PortBuildWebGL] EditorBuildSettings 未启用必需场景: " + p);
            EditorApplication.Exit(2);
            return enabled;
        }
        if (enabled.Length > 0 && enabled[0] != RequiredScenes[0])
        {
            Debug.LogError($"[PortBuildWebGL] 构建场景顺序错误: 首位是 {enabled[0]}, 应为 {RequiredScenes[0]}");
            EditorApplication.Exit(2);
        }
        return enabled;
    }

    private static void ValidateScenesExist(string[] scenes, bool strict)
    {
        var missing = scenes.Where(p => !File.Exists(p)).ToList();
        if (missing.Count > 0)
        {
            foreach (var p in missing) Debug.LogError("[PortBuildWebGL] 缺少场景文件: " + p);
            EditorApplication.Exit(2);
            return;
        }
        if (strict && scenes.Length == 0)
        {
            Debug.LogError("[PortBuildWebGL] 场景列表为空 (退出码 2)");
            EditorApplication.Exit(2);
        }
    }

    // ---- 门 2: 配置 ----

    private static void ApplyPlayerSettings(bool isDevelopment, bool isDebugUi)
    {
        PlayerSettings.companyName = CompanyName;
        PlayerSettings.productName = ProductName;
        PlayerSettings.bundleVersion = PortVersion.Name + (isDebugUi ? "-dbg" : "");

        // 颜色空间 / 片头 / 方向: 与 Android 版同口径 (原版 Linear, 关 Unity logo, 横屏)
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SplashScreen.show = false;
        PlayerSettings.SplashScreen.showUnityLogo = false;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.runInBackground = true;

        // 脚本后端 / 裁剪: WebGL 固定 IL2CPP; 本作有反射/Harmony 路径 → 保行为一致, 不裁引擎代码
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.WebGL, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.Low);
        PlayerSettings.stripEngineCode = false;
        PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.WebGL,
            isDevelopment ? Il2CppCompilerConfiguration.Debug : Il2CppCompilerConfiguration.Release);

        // 图形 API: 只用 WebGL2 (OpenGLES3)。Linear 颜色空间 + ETC2 贴图都要求 WebGL2
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });

        // 贴图压缩: ETC2 是 WebGL2 规范里强制支持的格式 → 电脑/手机浏览器共用同一份包
        EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ETC2;

        // 发布设置: Gzip + 解压兜底(没配 Content-Encoding 的静态托管也能跑); IndexedDB 缓存; 哈希文件名
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.nameFilesAsHashes = true;
        PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
        PlayerSettings.WebGL.template = "APPLICATION:Default";

        // v1.92 fix: 本工程从 PC 工程迁来, ProjectSettings 里 WebGL 内存字段是 0 →
        //   emcc 报 "INITIAL_MEMORY must be larger than TOTAL_STACK, was 0 (TOTAL_STACK=5242880)" 链接失败。
        //   显式给初值: 初始 512MB(要装 ~128MB 场景数据 + DLC 内存包 + IndexedDB 缓存), 几何增长上限 2048MB。
        PlayerSettings.WebGL.memorySize = 512;
        PlayerSettings.WebGL.initialMemorySize = 512;
        PlayerSettings.WebGL.maximumMemorySize = 2048;
        PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
        PlayerSettings.WebGL.geometricMemoryGrowthStep = 0.2f;
        PlayerSettings.WebGL.memoryGeometricGrowthCap = 96;

        ApplyEditionDefines(isDebugUi);

        Debug.Log($"[PortBuildWebGL] settings ver={PlayerSettings.bundleVersion} color={PlayerSettings.colorSpace} " +
                  $"apis=[{string.Join(",", PlayerSettings.GetGraphicsAPIs(BuildTarget.WebGL) ?? new GraphicsDeviceType[0])}] " +
                  $"strip={PlayerSettings.GetManagedStrippingLevel(BuildTargetGroup.WebGL)} " +
                  $"tex=ETC2 compress={PlayerSettings.WebGL.compressionFormat} fallback={PlayerSettings.WebGL.decompressionFallback}");
    }

    private static void ApplyEditionDefines(bool debugUi)
    {
        var group = BuildTargetGroup.WebGL;
        var defs = new List<string>(PlayerSettings.GetScriptingDefineSymbolsForGroup(group).Split(';'));
        defs.RemoveAll(d => string.IsNullOrEmpty(d));
        bool had = defs.Contains(DebugUiDefine);
        if (debugUi && !had) defs.Add(DebugUiDefine);
        if (!debugUi && had) defs.Remove(DebugUiDefine);
        PlayerSettings.SetScriptingDefineSymbolsForGroup(group, string.Join(";", defs));
        Debug.Log("[PortBuildWebGL] edition=" + (debugUi ? "debug" : "play") + " defines=" + string.Join(";", defs));
    }

    // ---- 门 3: 回读 + Shader 编译检查 ----

    private static void VerifyAppliedSettings()
    {
        var failures = new List<string>();

        var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.WebGL);
        if (apis == null || apis.Length != 1 || apis[0] != GraphicsDeviceType.OpenGLES3)
            failures.Add($"GraphicsAPIs 回读=[{string.Join(",", apis ?? new GraphicsDeviceType[0])}] 期望=[OpenGLES3(WebGL2)]");
        if (PlayerSettings.colorSpace != ColorSpace.Linear)
            failures.Add($"colorSpace 回读={PlayerSettings.colorSpace}, 期望 Linear");
        if (PlayerSettings.stripEngineCode)
            failures.Add("stripEngineCode 回读为 true, 期望 false(本作有反射路径)");
        if (PlayerSettings.GetManagedStrippingLevel(BuildTargetGroup.WebGL) != ManagedStrippingLevel.Low)
            failures.Add("ManagedStrippingLevel 回读非 Low");
        if (PlayerSettings.WebGL.compressionFormat != WebGLCompressionFormat.Gzip)
            failures.Add("WebGL.compressionFormat 回读非 Gzip");
        if (!PlayerSettings.WebGL.decompressionFallback)
            failures.Add("WebGL.decompressionFallback 回读为 false(无响应头托管会解压失败)");
        if (PlayerSettings.WebGL.initialMemorySize <= 0)
            failures.Add($"WebGL.initialMemorySize 回读={PlayerSettings.WebGL.initialMemorySize}(<=0 会让 emcc 以 INITIAL_MEMORY=0 链接失败)");
        if (PlayerSettings.WebGL.maximumMemorySize <= 0)
            failures.Add($"WebGL.maximumMemorySize 回读={PlayerSettings.WebGL.maximumMemorySize}");

        if (failures.Count > 0)
        {
            foreach (var f in failures) Debug.LogError("[PortBuildWebGL] 设置回读失败: " + f);
            Debug.LogError("[PortBuildWebGL] 严格模式拒绝出包(退出码 3)");
            EditorApplication.Exit(3);
            return;
        }
        Debug.Log($"[PortBuildWebGL] 设置回读一致: OpenGLES3(WebGL2) / Linear / stripEngineCode=false / Gzip+fallback / mem={PlayerSettings.WebGL.initialMemorySize}~{PlayerSettings.WebGL.maximumMemorySize}MB {PlayerSettings.WebGL.memoryGrowthMode}");
    }

    // 工程内 Shader 全量编译检查(WebGL 目标): 任何一个 shader 在 GLSL ES 3.0 下编不过就拒绝出包。
    private static void ScanShaderMessages()
    {
        var guids = AssetDatabase.FindAssets("t:Shader");
        var customRoot = "Assets/Shaders/";
        var customCount = 0;
        var bad = 0;
        var loaded = 0;

        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
            if (path.StartsWith(customRoot, StringComparison.Ordinal)) customCount++;

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null) continue;
            loaded++;

            var n = ShaderUtil.GetShaderMessageCount(shader);
            if (n <= 0) continue;
            bad++;
            Debug.LogError($"[PortBuildWebGL] Shader 编译消息: {path} ({shader.name}) 共 {n} 条");
            if (n <= 8)
            {
                foreach (var m in ShaderUtil.GetShaderMessages(shader)) Debug.LogError("    " + m.message);
            }
        }

        Debug.Log($"[PortBuildWebGL] shader 检查(WebGL): 资产 {guids.Length} / 载入 {loaded} / Assets/Shaders 下 {customCount} / 有错误 {bad}");
        if (loaded == 0)
        {
            Debug.LogError("[PortBuildWebGL] 工程内没有任何 Shader 资产 (退出码 3)");
            EditorApplication.Exit(3);
            return;
        }
        if (bad > 0)
        {
            Debug.LogError("[PortBuildWebGL] 存在 WebGL 下编译不过的 Shader, 严格模式拒绝出包(退出码 3)");
            EditorApplication.Exit(3);
            return;
        }
        var minCustom = ParseInt(Env("STRICT_MIN_CUSTOM_SHADERS", "20"), 20);
        if (minCustom > 0 && customCount < minCustom)
        {
            Debug.LogError($"[PortBuildWebGL] Assets/Shaders 下只有 {customCount} 个 Shader, 基线要求至少 {minCustom}");
            EditorApplication.Exit(3);
        }
    }

    // ---- 门 5: 产物 ----

    private static void VerifyBuildArtifact()
    {
        var failures = new List<string>();
        var index = Path.Combine(OutputDir, "index.html");
        if (!File.Exists(index)) failures.Add("缺 " + index);

        var buildDir = Path.Combine(OutputDir, "Build");
        var files = Directory.Exists(buildDir) ? Directory.GetFiles(buildDir) : new string[0];
        bool hasWasm = files.Any(f => f.EndsWith(".wasm", StringComparison.OrdinalIgnoreCase));
        bool hasData = files.Any(f => f.EndsWith(".data", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".data.br", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".data.gz", StringComparison.OrdinalIgnoreCase));
        bool hasLoader = files.Any(f => f.EndsWith(".loader.js", StringComparison.OrdinalIgnoreCase));
        if (!hasWasm) failures.Add("Build/ 下没有 .wasm");
        if (!hasData) failures.Add("Build/ 下没有 .data");
        if (!hasLoader) failures.Add("Build/ 下没有 .loader.js");

        long total = 0;
        foreach (var f in Directory.GetFiles(OutputDir, "*", SearchOption.AllDirectories))
        {
            try { total += new FileInfo(f).Length; } catch { }
        }
        if (total < 5_000_000) failures.Add($"产物过小 total={total}B (<5MB, 说明资源/场景没进包)");

        // DLC: StreamingAssets/dlc_webgl/ 两个 bundle 必须真的在产物里
        var dlcDir = Path.Combine(OutputDir, "StreamingAssets", "dlc_webgl");
        foreach (var name in new[] { "cities_dlc", "spirits_dlc" })
        {
            var f = Path.Combine(dlcDir, name);
            if (!File.Exists(f) || new FileInfo(f).Length < 100_000)
                failures.Add("产物缺 DLC bundle " + f);
        }

        if (failures.Count > 0)
        {
            foreach (var f in failures) Debug.LogError("[PortBuildWebGL] 产物不合格: " + f);
            Debug.LogError("[PortBuildWebGL] 严格模式拒绝交付(退出码 4)");
            EditorApplication.Exit(4);
            return;
        }
        Debug.Log($"[PortBuildWebGL] 产物检查通过: {OutputDir} 共 {total / 1024 / 1024} MB, Build/ {files.Length} 个文件, DLC 2 个");
        Debug.Log("[PortBuildWebGL] OK: 全部门通过");
        EditorApplication.Exit(0);
    }

    // ---- 环境变量 ----

    private static string Env(string key, string fallback)
    {
        var v = Environment.GetEnvironmentVariable(key);
        return string.IsNullOrEmpty(v) ? fallback : v.Trim();
    }

    private static int ParseInt(string value, int fallback)
    {
        return int.TryParse(value, out var v) ? v : fallback;
    }
}
#endif