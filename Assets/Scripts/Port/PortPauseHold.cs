// PortPauseHold.cs — 轻点右上角「时间格」= 进暂停菜单 (v1.82: 长按 → 单击)
//
// 背景: 安卓没有 Esc。早期 v1.17 是"按住时间栏 0.7 秒"才进暂停; 用户明确要求改成
// "点一下就直接进"(等同原版暂停菜单 PauseScreen: 继续/选项/图鉴/主菜单)。
//
// 区域不再用"屏幕右侧 45% + 顶部 14%"这种估算, 而是直接拿 GameScreen.TimeRect 的实测屏幕矩形,
// 并显式挖掉原版 ▶(GameSpeedButton) 的矩形 —— 保证 ▶ 仍然是它自己的速度循环, 互不抢。
// 只在 GameScreen 上生效; 拖卡过程中(DraggingDraggable != null)不触发, 避免拖拽误暂停。
#if UNITY_EDITOR || UNITY_ANDROID
using System;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace StacklandsPort
{
    public class PortPauseHold : MonoBehaviour
    {
        const string Tag = "[PortPauseHold] ";
        const float PadPx = 10f;

        bool _prevDown;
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
            bool down = false;
            Vector2 pos = Vector2.zero;
            try
            {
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

                if (down && !_prevDown && HitTimeCell(pos)) Fire();
            }
            catch (Exception e)
            {
                if (Time.unscaledTime - _lastLog > 10f) { _lastLog = Time.unscaledTime; PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
            }
            finally { _prevDown = down; }
        }

        static Rect? ScreenRect(RectTransform rt)
        {
            if (rt == null) return null;
            try
            {
                var c = rt.GetComponentInParent<Canvas>();
                Canvas root = (c != null && c.rootCanvas != null) ? c.rootCanvas : c;
                Camera cam = null;
                if (root != null && root.renderMode != RenderMode.ScreenSpaceOverlay)
                    cam = root.worldCamera != null ? root.worldCamera : Camera.main;

                var w = new Vector3[4];
                rt.GetWorldCorners(w);          // 0=左下 1=左上 2=右上 3=右下
                Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, w[0]);
                Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, w[2]);
                float x0 = Mathf.Min(bl.x, tr.x), y0 = Mathf.Min(bl.y, tr.y);
                float x1 = Mathf.Max(bl.x, tr.x), y1 = Mathf.Max(bl.y, tr.y);
                if (x1 - x0 < 2f || y1 - y0 < 2f) return null;
                return Rect.MinMaxRect(x0, y0, x1, y1);
            }
            catch { return null; }
        }

        static Rect Expand(Rect r, float pad)
        {
            return Rect.MinMaxRect(r.xMin - pad, r.yMin - pad, r.xMax + pad, r.yMax + pad);
        }

        bool HitTimeCell(Vector2 screenPos)
        {
            var cv = GameCanvas.instance;
            if (cv == null) return false;
            var gc = cv.CurrentScreen as GameScreen;
            if (gc == null) return false;                 // 暂停菜单/主菜单上不接管
            var wm = WorldManager.instance;
            if (wm == null || wm.DraggingDraggable != null) return false;

            var cell = ScreenRect(gc.TimeRect);
            if (cell == null)
            {
                // TimeRect 未就绪时的兜底: 屏右上角, 右边界留出 ▶ 的余量
                return screenPos.x > Screen.width * 0.55f && screenPos.x < Screen.width * 0.93f
                       && screenPos.y > Screen.height * 0.86f;
            }
            if (!Expand(cell.Value, PadPx).Contains(screenPos)) return false;

            // 挖掉原版 ▶: 那颗点一下仍走它自己的 0/1/5 循环
            var sp = ScreenRect(gc.GameSpeedButton != null ? gc.GameSpeedButton.transform as RectTransform : null);
            if (sp != null && Expand(sp.Value, 4f).Contains(screenPos)) return false;

            return true;
        }

        void Fire()
        {
            try
            {
                var wm = WorldManager.instance;
                if (wm == null) return;
                wm.TogglePause();     // 原版: Paused → SetScreen<PauseScreen>(); 再点则回 Playing
                PortLog.Write(Tag + "轻点时间格 → TogglePause(), GameState=" + wm.CurrentGameState);
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "TogglePause 失败 " + e.GetType().Name + " " + e.Message);
            }
        }
    }
}
#endif
