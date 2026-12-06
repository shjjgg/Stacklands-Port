// PortDeviceTier.cs — v1.68 设备分档(高/中/低)与画质落地
//
// 目标: 低端机不靠"跑起来发现卡了再降"这种事后补救, 开局就按硬件定档;
//       高端机一点不碰, 保持 1:1 基线。
//
// 分档判据只用 SystemInfo 的离线可得字段(RAM/核数/GPU 名/着色器级别/最大贴图),
// 不做任何跑分, 冷启动零开销。所有落地动作写日志, 可用 port_quality 文件强制覆盖。
//
// 档位动作(只动"明显拖 GPU/CPU 但与画面构图无关"的项):
//   高: 全不动(AA8 / 4 盏像素灯 / 阴影 30m / 60fps) —— 与原版一致
//   中: AA4 / 2 盏 / 阴影 20m / 60fps
//   低: AA0 / 1 盏 / 硬阴影 10m / 30fps
//
// 覆盖方式: <persistentDataPath>/port_quality 写一行 auto / high / mid / low
#if UNITY_EDITOR || UNITY_ANDROID
using System.Collections;
using System.IO;
using UnityEngine;

namespace StacklandsPort
{
    public class PortDeviceTier : MonoBehaviour
    {
        const string Tag = "[DeviceTier] ";
        public enum Tier { High = 0, Mid = 1, Low = 2 }
        public static Tier Current = Tier.High;
        static PortDeviceTier _inst;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("[PortDeviceTier]");
            Object.DontDestroyOnLoad(go);
            _inst = go.AddComponent<PortDeviceTier>();
        }

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(1.5f);   // 让首帧/开场先过去
            try { Apply(); } catch (System.Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name); }
        }

        static Tier Detect(out string why)
        {
            int mem = SystemInfo.systemMemorySize;          // MB
            int gmem = SystemInfo.graphicsMemorySize;       // MB
            int cores = SystemInfo.processorCount;
            int sl = SystemInfo.graphicsShaderLevel;
            int maxTex = SystemInfo.maxTextureSize;
            string gpu = SystemInfo.graphicsDeviceName ?? "";
            string lower = gpu.ToLowerInvariant();

            why = "mem=" + mem + " gmem=" + gmem + " cores=" + cores + " sl=" + sl
                + " maxTex=" + maxTex + " gpu=" + gpu;

            // —— 低端硬判据 ——
            if (mem > 0 && mem <= 3072) { why += " ⇒ 内存≤3G"; return Tier.Low; }
            if (cores > 0 && cores <= 4) { why += " ⇒ 核数≤4"; return Tier.Low; }
            if (sl > 0 && sl < 50) { why += " ⇒ 着色器级别<50(ES2级)"; return Tier.Low; }
            if (maxTex > 0 && maxTex < 4096) { why += " ⇒ 最大贴图<4096"; return Tier.Low; }
            // v1.73: Adreno 5xx 不能一刀切 Low。骁龙660(Adreno 512)/骁龙8xx 的 530/540 有 4-wide ALU
            //   与 Vulkan 1.0, 跑 Mid 档(AA4/灯2/HardOnly/距离20/60fps)才是"流畅"而不是被锁 30fps。
            bool adreno5Mid = lower.Contains("512") || lower.Contains("530") || lower.Contains("540");
            if ((lower.Contains("adreno (tm) 5") || lower.Contains("adreno 5")) && adreno5Mid)
            { why += " ⇒ Adreno 512/530/540 归中端"; return Tier.Mid; }
            if (lower.Contains("adreno (tm) 5") || lower.Contains("adreno 5")
                || lower.Contains("mali-t") || lower.Contains("mali-4")
                || lower.Contains("powervr ge") || lower.Contains("powervr rogue")
                || lower.Contains("adreno (tm) 6") && (lower.Contains("610") || lower.Contains("612") || lower.Contains("615") || lower.Contains("616") || lower.Contains("618") || lower.Contains("619") || lower.Contains("620") || lower.Contains("630")))
            { why += " ⇒ GPU 属于低端清单"; return Tier.Low; }

            // —— 中端 ——
            if (mem > 0 && mem <= 6144) { why += " ⇒ 内存≤6G"; return Tier.Mid; }
            if (cores > 0 && cores <= 6) { why += " ⇒ 核数≤6"; return Tier.Mid; }
            if (gmem > 0 && gmem <= 2048) { why += " ⇒ 显存≤2G"; return Tier.Mid; }
            if (lower.Contains("adreno (tm) 6") || lower.Contains("mali-g5") || lower.Contains("mali-g7"))
            { why += " ⇒ GPU 属于中端清单"; return Tier.Mid; }

            return Tier.High;
        }

        static Tier Override(Tier d)
        {
            try
            {
                var p = Path.Combine(Application.persistentDataPath, "port_quality");
                if (!File.Exists(p)) return d;
                string s = File.ReadAllText(p).Trim().ToLowerInvariant();
                if (s.StartsWith("high")) { PortLog.Write(Tag + "port_quality=high 覆盖"); return Tier.High; }
                if (s.StartsWith("mid")) { PortLog.Write(Tag + "port_quality=mid 覆盖"); return Tier.Mid; }
                if (s.StartsWith("low")) { PortLog.Write(Tag + "port_quality=low 覆盖"); return Tier.Low; }
            }
            catch { }
            return d;
        }

        static void Apply()
        {
            string why;
            Tier t = Override(Detect(out why));
            Current = t;

            // 记录落地前的原始值, 便于对照 PC 1:1 基线
            string before = "AA=" + QualitySettings.antiAliasing + " 灯=" + QualitySettings.pixelLightCount
                + " 阴影=" + QualitySettings.shadows + " 距离=" + QualitySettings.shadowDistance.ToString("0.0")
                + " fps=" + Application.targetFrameRate;

            try { QualitySettings.vSyncCount = 0; } catch { }

            if (t == Tier.Mid)
            {
                QualitySettings.antiAliasing = 4;
                QualitySettings.pixelLightCount = 2;
                QualitySettings.shadows = ShadowQuality.HardOnly;
                QualitySettings.shadowDistance = 20f;
                Application.targetFrameRate = 60;
            }
            else if (t == Tier.Low)
            {
                QualitySettings.antiAliasing = 0;
                QualitySettings.pixelLightCount = 1;
                QualitySettings.shadows = ShadowQuality.HardOnly;
                QualitySettings.shadowDistance = 10f;
                Application.targetFrameRate = 30;
            }

            PortLog.Write(Tag + "档位=" + t + " (" + why + ")");
            PortLog.Write(Tag + "落地 前[" + before + "] 后[AA=" + QualitySettings.antiAliasing
                + " 灯=" + QualitySettings.pixelLightCount + " 阴影=" + QualitySettings.shadows
                + " 距离=" + QualitySettings.shadowDistance.ToString("0.0")
                + " fps=" + Application.targetFrameRate + "]");
        }
    }
}
#endif
