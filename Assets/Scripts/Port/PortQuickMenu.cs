using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StacklandsPort
{
    /// <summary>
    /// 进游戏后补一个"设置"按钮(安卓没有 Esc)。样式照原版: 纸张框 sketchy_box_2 + 世界字体,
    /// 点击 = WorldManager.TogglePause() 再自动点暂停面板里的 Options, 直接进原版设置页。
    /// </summary>
    public static class PortQuickMenu
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortQuickMenu]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        internal sealed class Runner : MonoBehaviour
        {
            Button _btn;
            bool _built;
            GameObject _root;
            float _nextCheck;

            void Update()
            {
                if (_built)
                {
                    // v0.36: FindObjectsOfType<TMP_Text> 很贵, 之前每帧跑; 改成 0.2s 一次, 找到字体立刻停
                    if (Time.realtimeSinceStartup >= _nextFontCheck)
                    {
                        _nextFontCheck = Time.realtimeSinceStartup + 0.2f;
                        TryAssignChineseFont();
                    }
                    // 主菜单没有 GameScreen, 按钮应当隐藏(原版也没有这个按钮)
                    if (Time.realtimeSinceStartup >= _nextCheck)
                    {
                        _nextCheck = Time.realtimeSinceStartup + 1f;
                        var gs = GameObject.Find("GameScreen");
                        bool inGame = gs != null && gs.activeInHierarchy;
                        if (_root != null && _root.activeSelf != inGame) _root.SetActive(inGame);
                    }
                    return;
                }
                if (SceneManager.GetActiveScene().name != "SampleScene") return;
                if (Time.realtimeSinceStartup < 2f) return;
                _built = true;
                try { Build(); }
                catch (Exception e) { PortLog.Write("[PortQuickMenu] build failed: " + e); }
            }

            void Build()
            {
                var root = new GameObject("PortQuickMenuCanvas");
                _root = root;
                root.transform.SetParent(transform, false);
                var canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 4000;
                var scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 1f;   // v0.36: 按高度匹配, 20:9 等长屏上按钮尺寸与原设计一致
                root.AddComponent<GraphicRaycaster>();

                // v1.17: 不再自建"设置"按钮 —— 原版齿轮按钮本身就能开设置, 我们那块纸白方块
                //   既多余又简陋(还导致进游戏瞬间闪现)。暂停/设置改由长按顶部时间栏触发(PortPauseHold)。
                //   这里只保留 Canvas 与字体探测, 免得中文 UI 字体丢失。
                PortLog.Marker("quickmenu canvas only, no button");
            }

            static TMPro.TMP_FontAsset FindAnySceneFont()
            {
                var texts = UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    if (texts[i] != null && texts[i].font != null) return texts[i].font;
                }
                return null;
            }

            TMPro.TMP_Text _label;
            int _fontFrames;
            float _nextFontCheck;

            /// <summary>
            /// 建按钮时游戏 UI 可能还没把世界字体挂上, 拿到的是 LiberationSans SDF(无中文) → 显示 □。
            /// 所以建完后连续几帧找自带『设』字的字体再赋值。
            /// </summary>
            void TryAssignChineseFont()
            {
                if (_label == null || (_label.font != null && _label.font.HasCharacter('设'))) return;
                if (_fontFrames++ > 240) return;
                var texts = UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    var f = texts[i] != null ? texts[i].font : null;
                    if (f != null && f.HasCharacter('设') && f.HasCharacter('置'))
                    {
                        _label.font = f;
                        PortLog.Write("[PortQuickMenu] 使用字体 " + f.name);
                        return;
                    }
                }
            }

            void OnClick()
            {
                PortLog.Marker("quickmenu click");
                if (!InvokePause())
                {
                    PortLog.Write("[PortQuickMenu] WorldManager.TogglePause 未找到");
                    return;
                }
                StartCoroutine(OpenOptionsNextFrame());
            }

            static bool InvokePause()
            {
                try
                {
                    var all = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        var mb = all[i];
                        if (mb == null || mb.GetType().Name != "WorldManager") continue;
                        var m = mb.GetType().GetMethod("TogglePause",
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                            null, Type.EmptyTypes, null);
                        if (m == null) continue;
                        m.Invoke(mb, null);
                        return true;
                    }
                }
                catch (Exception e)
                {
                    PortLog.Write("[PortQuickMenu] TogglePause 调用失败: " + e);
                }
                return false;
            }

            IEnumerator OpenOptionsNextFrame()
            {
                yield return null;
                yield return null;
                var clicked = TryClickOptions();
                if (!clicked)
                {
                    // 有的版本暂停面板要一帧动画后才可点, 再等一帧
                    yield return new WaitForSecondsRealtime(0.2f);
                    clicked = TryClickOptions();
                }
                if (clicked) PortLog.Marker("quickmenu opened options screen");
                else PortLog.Write("[PortQuickMenu] 暂停面板里的 Options 按钮没找到: " + DumpButtonNames());
            }

            static bool TryClickOptions()
            {
                var buttons = UnityEngine.Object.FindObjectsOfType<Button>(true);
                for (int i = 0; i < buttons.Length; i++)
                {
                    var b = buttons[i];
                    if (b == null || !b.gameObject.activeInHierarchy) continue;
                    var n = b.gameObject.name;
                    if (n != "Options" && n != "OptionsButton" && !n.StartsWith("Options ")) continue;
                    b.onClick.Invoke();
                    return true;
                }
                return false;
            }

            static string DumpButtonNames()
            {
                var sb = new System.Text.StringBuilder();
                var buttons = UnityEngine.Object.FindObjectsOfType<Button>(true);
                for (int i = 0; i < buttons.Length && i < 40; i++)
                {
                    if (buttons[i] == null) continue;
                    sb.Append(buttons[i].gameObject.name)
                      .Append(buttons[i].gameObject.activeInHierarchy ? "(on) " : "(off) ");
                }
                return sb.ToString();
            }
        }
    }
}
