using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

namespace StacklandsPort
{
    /// <summary>
    /// v1.19: 弱机性能整形(带 A/B 实测, 不猜)。
    ///
    /// v1.18 日志把证据摆得很清楚:
    ///   V2571A(Android 16 / Adreno): p50=33.2ms p95=33.3 —— 恒定 30fps, 半分辨率试验 33.5→33.9ms,
    ///     降缓冲没用 → 不是 GPU 填充率瓶颈。
    ///   V2057A(Android 10 / Vulkan 1.1 / Adreno 6xx): p50=p95=133.0ms —— 恒定 7.5fps,
    ///     而 FrameTiming 的 gpuFrameTime 恒 0, 老设备上拿不到 GPU 时间, 之前那套"半分辨率试验"
    ///     用 0ms 当基准, 打出来的 "降 -923774%" 完全是垃圾数据。
    ///
    /// 做法: 不再信 gpuFrameTime, 只用墙钟 dt 的中位数; 依次做 4 组 3.5 秒 A/B:
    ///   ① 渲染缓冲 0.65(动态分辨率, 不动 UI 尺寸)  ② MSAA 关  ③ 实时阴影关  ④ 后处理层关
    /// 每组"试→测→有增益(≥12%)就保留, 否则回滚", 全部动作写日志。只在 p50 超过 33ms 时才启动,
    /// 顺跑的机器一点不碰(保 1:1)。
    /// </summary>
    public static class PortPerfGuard
    {
        const string Tag = "[PerfGuard] ";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!PortMobileGate.Active) return;   // v1.92: 桌面 WebGL 不降画质
            var go = new GameObject("[PortPerfGuard]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        internal sealed class Runner : MonoBehaviour
        {
            readonly Queue<float> _dts = new Queue<float>(256);

            void Update()
            {
                float dt = Time.unscaledDeltaTime;
                if (dt > 0.0001f && dt < 0.5f)          // 丢掉场景加载造成的长帧
                {
                    _dts.Enqueue(dt);
                    while (_dts.Count > 180) _dts.Dequeue();
                }
            }

            float Median()
            {
                if (_dts.Count < 10) return 0f;
                float[] a = new float[_dts.Count];
                int i = 0;
                foreach (var v in _dts) a[i++] = v;
                Array.Sort(a);
                return a[a.Length / 2];
            }

            IEnumerator Start()
            {
                yield return new WaitForSecondsRealtime(8f);   // 让开场/菜单先跑完
                float baseP50 = Median();
                if (baseP50 <= 0f) { PortLog.Write(Tag + "没有样本, 跳过"); yield break; }

                PortLog.Write(Tag + "基准 p50=" + (baseP50 * 1000f).ToString("0.0") + "ms (" +
                    (1f / baseP50).ToString("0.0") + "fps) gpu时间可用=" + GpuOk()
                    + " 分辨率=" + Screen.width + "x" + Screen.height + " msaa=" + QualitySettings.antiAliasing
                    + " 阴影=" + QualitySettings.shadows + " 缓冲=" + ScalableBufferManager.widthScaleFactor.ToString("0.00"));

                // v1.52: 阈值抬到 40ms(25fps)。33.2ms(=30fps 锁帧)在本机上会被判成"不达标",
                //   于是每次开局都跑 4 组 3.5 秒试验(共约 14s 的画面抖动/掉帧, 用户报"卡了几秒")。
                //   本机实测四组增益全为 +0%, 说明这些改动对 30fps 锁帧毫无作用, 纯副作用。
                if (baseP50 < 0.040f) { PortLog.Write(Tag + "已达标(≥25fps, 或锁 30fps), 不动任何画质"); yield break; }

                // ① 动态分辨率
                yield return Trial("缓冲0.65", baseP50,
                    () => { ScalableBufferManager.ResizeBuffers(0.65f, 0.65f); },
                    () => { ScalableBufferManager.ResizeBuffers(1f, 1f); });

                // v1.52: ②③④(MSAA/阴影/后处理)整段跳过 —— 它们会改变画面观感(与 1:1 目标冲突),
                //   且本机实测增益 0%; 只保留 ① 动态分辨率(有明确回滚, 不改观感只改清晰度)。
                int aa = QualitySettings.antiAliasing;
                if (false) yield return Trial("MSAA关", Median(),
                    () =>
                    {
                        QualitySettings.antiAliasing = 0;
                        foreach (var cam in UnityEngine.Object.FindObjectsOfType<Camera>())
                            if (cam != null) cam.allowMSAA = false;
                    },
                    () =>
                    {
                        QualitySettings.antiAliasing = aa;
                        foreach (var cam in UnityEngine.Object.FindObjectsOfType<Camera>())
                            if (cam != null) cam.allowMSAA = true;
                    });

                // ③ 实时阴影
                var sh = QualitySettings.shadows;
                if (false) yield return Trial("阴影关", Median(),
                    () =>
                    {
                        QualitySettings.shadows = ShadowQuality.Disable;
                        foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>())
                            if (l != null && l.type == LightType.Directional) l.shadows = LightShadows.None;
                    },
                    () =>
                    {
                        QualitySettings.shadows = sh;
                        foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>())
                            if (l != null && l.type == LightType.Directional) l.shadows = LightShadows.Hard;
                    });

                // ④ 后处理
                if (false) yield return Trial("后处理层关", Median(),
                    () =>
                    {
                        foreach (var l in UnityEngine.Object.FindObjectsOfType<PostProcessLayer>())
                            if (l != null) l.enabled = false;
                    },
                    () =>
                    {
                        foreach (var l in UnityEngine.Object.FindObjectsOfType<PostProcessLayer>())
                            if (l != null) l.enabled = true;
                    });

                float fin = Median();
                PortLog.Write(Tag + "收尾 p50=" + (fin * 1000f).ToString("0.0") + "ms (" + (1f / Mathf.Max(fin, 1e-4f)).ToString("0.0")
                    + "fps) 缓冲=" + ScalableBufferManager.widthScaleFactor.ToString("0.00")
                    + " 实际=" + ScalableBufferManager.widthScaleFactor.ToString("0.00") + "x"
                    + " msaa=" + QualitySettings.antiAliasing + " 阴影=" + QualitySettings.shadows);
            }

            /// <summary>单组试验: 应用 → 等 3.5s → 量中位数 → 增益 ≥12% 保留, 否则回滚。</summary>
            IEnumerator Trial(string name, float before, Action apply, Action revert)
            {
                yield return Trial(name, before, apply, revert, null);
            }

            IEnumerator Trial(string name, float before, Action apply, Action revert, Func<object> applyAndReturnOld)
            {
                object old = null;
                try
                {
                    if (applyAndReturnOld != null) old = applyAndReturnOld();
                    else if (apply != null) apply();
                }
                catch (Exception e) { PortLog.Write(Tag + name + " 应用失败 " + e.GetType().Name); yield break; }

                yield return new WaitForSecondsRealtime(1.2f);
                _dts.Clear();
                yield return new WaitForSecondsRealtime(3.5f);
                float after = Median();
                bool keep = after > 0f && before > 0f && after <= before * 0.88f;

                PortLog.Write(Tag + name + " " + (before * 1000f).ToString("0.0") + "ms → "
                    + (after * 1000f).ToString("0.0") + "ms (" + ((after / Mathf.Max(before, 1e-4f) - 1f) * 100f).ToString("+0;-0") + "%) "
                    + (keep ? "保留" : "回滚"));

                if (!keep)
                {
                    try
                    {
                        if (old != null && old is ShadowQuality) QualitySettings.shadows = (ShadowQuality)old;
                        if (revert != null) revert();
                    }
                    catch (Exception e) { PortLog.Write(Tag + name + " 回滚失败 " + e.GetType().Name); }
                    // 阴影关回滚时把光源也还原
                    if (old is ShadowQuality)
                        foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>())
                            if (l != null && l.type == LightType.Directional) l.shadows = LightShadows.Hard;
                }
            }

            static bool GpuOk()
            {
                try
                {
                    var ft = new FrameTiming[1];
                    FrameTimingManager.CaptureFrameTimings();
                    return FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0.01;
                }
                catch { return false; }
            }
        }
    }
}
