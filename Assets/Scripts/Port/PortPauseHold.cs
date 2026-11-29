// PortPauseHold.cs — 长按顶部时间栏 = 暂停/继续 (v1.17)
//
// 背景: 安卓没有 Esc, 之前靠两个自建按钮进暂停, 但它们既简陋又会在进游戏瞬间闪现。
// 这里改成"不给屏幕加任何新元素": 手指按住右上角时间栏(原版 ▶ 那条)超过 0.7 秒,
// 直接调 WorldManager.TogglePause(); 短按仍然交给原版 ▶ 按钮自己处理, 互不抢。
using System;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace StacklandsPort
{
    public class PortPauseHold : MonoBehaviour
    {
        const string Tag = "[PortPauseHold] ";
        const float HoldSeconds = 0.7f;

        float _start = -1f;
        bool _fired;
        float _lastLog = -999f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("PortPauseHold");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PortPauseHold>();
        }

        void Update()
        {
            try
            {
                bool down = false;
                Vector2 pos = Vector2.zero;

                if (Touch.activeTouches.Count > 0)
                {
                    var t = Touch.activeTouches[0];
                    down = true;
                    pos = t.screenPosition;
                }
                else
                {
                    var m = UnityEngine.InputSystem.Mouse.current;
                    if (m != null && m.leftButton.isPressed) { down = true; pos = m.position.ReadValue(); }
                }

                // 顶部时间栏: 横向右侧 45% 区域内、纵向最上面 14%
                bool inBar = pos.x > Screen.width * 0.55f && pos.y > Screen.height * 0.86f;

                if (down && inBar)
                {
                    if (_start < 0f) { _start = Time.unscaledTime; _fired = false; }
                    else if (!_fired && Time.unscaledTime - _start >= HoldSeconds)
                    {
                        _fired = true;
                        Pause();
                    }
                }
                else
                {
                    _start = -1f;
                    _fired = false;
                }
            }
            catch (Exception e)
            {
                if (Time.unscaledTime - _lastLog > 10f) { _lastLog = Time.unscaledTime; PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
            }
        }

        void Pause()
        {
            try
            {
                var wm = WorldManager.instance;
                if (wm == null) { PortLog.Write(Tag + "WorldManager.instance=null"); return; }
                wm.TogglePause();
                PortLog.Write(Tag + "长按时间栏 → TogglePause(), 现在 GameState=" + wm.CurrentGameState);
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "TogglePause 失败 " + e.GetType().Name + " " + e.Message);
            }
        }
    }
}
