using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace StacklandsPort
{
    /// <summary>
    /// 后处理亮度治理 (v0.42)。
    ///
    /// 现场取证(真机日志 14:47:53 vs 14:48:05):
    ///   v0.41 的关闭动作发生在 "PostProcessLayer 数量=0" 的时刻 —— 相机与 Volume 还没实例化,
    ///   等它 12 秒后出现时 (RenderAudit: PostProcessLayer enabled=True, FocusVolume weight=1) 已经没人管了,
    ///   所以亮度一点没变。焦点体积里挂的是 Vignette, 一直 weight=1 生效。
    ///
    /// 修法: 起 60 秒, 每 0.5 秒扫一次, 逮到就关, 直到不再出现新的已启用层。
    /// 想保留后处理: 在 files 目录放空文件 postfx_on。
    /// </summary>
    public static class PortPostFxTame
    {
        const string Tag = "[PortPostFxTame] ";
        public static bool DisableAll = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!PortMobileGate.Active) return;   // v1.92: 桌面 WebGL 保留原版后处理
            var go = new GameObject("[PortPostFxTame]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        internal sealed class Runner : MonoBehaviour
        {
            IEnumerator Start()
            {
                bool wanted = false;
                try { wanted = File.Exists(Path.Combine(Application.persistentDataPath, "postfx_on")); } catch { }
                DisableAll = !wanted;
                PortLog.Write(Tag + "keepPostFx=" + wanted);

                // v0.88: 之前一启动就关, 正好把**开场工作室动画**(SokpopIntro 那套后处理)一起关掉,
                // 真机表现就是"开场动画有时候卡没了 / 直接跳过"。改成: 先让开场跑完(20 秒静默期),
                // 并且只在真正进入牌桌(WorldManager 有 CurrentBoard)之后才关, 菜单/过场期间一律保留。
                // v1.05: 不再干等 20 秒。真机截图实测整屏被压暗/去饱和到 0.78:
                //   白纸 (252,244,205) -> (202,200,185)、场地 (180,231,180) -> (140,181,140),
                //   黑位不动 -> 就是 PostProcessLayer 上 DeathPostProcessing(weight=1) + FocusVolume Vignette 在跑。
                //   原版这两个 volume 只在死亡/聚焦过场里由脚本拉起来, 常态应为 0。
                //   改成: 一进牌桌(WorldManager.CurrentBoard != null)就收, 200ms 一查, 不占开局。
                for (int i = 0; i < 400; i++)
                {
                    if (DisableAll && CanKill()) { Kill(); ZeroVolumes(); break; }
                    yield return new WaitForSecondsRealtime(0.2f);
                }

                for (int i = 0; i < 80; i++)
                {
                    if (DisableAll && CanKill()) { Kill(); ZeroVolumes(); }
                    if (i % 5 == 0) LogVolumes();
                    yield return new WaitForSecondsRealtime(0.5f);
                }
                PortLog.Write(Tag + "盯梢结束, 最后状态 enabled=" + CountEnabled());
            }

            static bool CanKill()
            {
                try
                {
                    var wm = WorldManager.instance;
                    if (wm == null || wm.CurrentBoard == null) return false;   // 主菜单 / 开场动画 / 过场
                    return true;
                }
                catch { return false; }
            }

            static int CountEnabled()
            {
                int n = 0;
                foreach (var l in Object.FindObjectsOfType<PostProcessLayer>())
                    if (l != null && l.enabled) n++;
                return n;
            }

            static void Kill()
            {
                foreach (var l in Object.FindObjectsOfType<PostProcessLayer>())
                {
                    if (l == null || !l.enabled) continue;
                    l.enabled = false;
                    PortLog.Write(Tag + "关闭 PostProcessLayer@" + l.name + " (相机 " + (l.GetComponent<Camera>() != null ? l.GetComponent<Camera>().name : "?") + ")");
                }
            }

            // 原版常态: Death/Focus 两个 volume 的 weight 由脚本按剧情拉起, 启动即 1 是移植侧的残留。
            static void ZeroVolumes()
            {
                foreach (var v in Object.FindObjectsOfType<PostProcessVolume>())
                {
                    if (v == null) continue;
                    string prof = "";
                    try { if (v.sharedProfile != null) prof = v.sharedProfile.name; } catch { }
                    if (prof.IndexOf("Death", System.StringComparison.Ordinal) < 0 &&
                        prof.IndexOf("Focus", System.StringComparison.Ordinal) < 0) continue;
                    if (v.weight <= 0f) continue;
                    float old = v.weight;
                    v.weight = 0f;
                    PortLog.Write(Tag + "volume " + v.name + " weight " + old + "->0 " + prof);
                }
            }

            static void LogVolumes()
            {
                foreach (var v in Object.FindObjectsOfType<PostProcessVolume>())
                {
                    if (v == null) continue;
                    string prof = "null";
                    try { if (v.sharedProfile != null) prof = v.sharedProfile.name; } catch { }
                    PortLog.Write(Tag + "volume " + v.name + " weight=" + v.weight + " " + prof);
                }
            }
        }
    }
}
