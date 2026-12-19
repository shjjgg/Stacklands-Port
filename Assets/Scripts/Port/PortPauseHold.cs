// PortPauseHold.cs — 轻点右上角「时间格」= 进暂停菜单 (v1.83)
//
// 背景: 安卓没有 Esc。早期 v1.17 是"按住时间栏 0.7 秒"才进暂停; 用户明确要求改成
// "点一下就直接进"(等同原版暂停菜单 PauseScreen: 继续/选项/图鉴/主菜单)。
//
// 区域按原版 prefab 实测几何: TopRight>TimeBackground(370x60, 即 GameSpeedButton 本体) 里,
// TimeText 占左 0..329, ▶ SpeedIcon 占右 329..355(=整格右侧 11%)。
// 所以命中区 = GameSpeedButton 矩形的左侧 89%, 最右 11% 留给原版 ▶ 继续做 0/1/5 速度循环。
// 只在 GameScreen 上生效; 拖卡过程中(DraggingDraggable != null)不触发, 避免拖拽误暂停。
#if UNITY_EDITOR || UNITY_ANDROID || UNITY_WEBGL
using System;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace StacklandsPort
{
    public class PortPauseHold : MonoBehaviour
    {
        const string Tag = "[PortPauseHold] ";
        const float PadPx = 8f;
        const float IconZoneFrac = 42f / 370f;   // 原版 ▶ 图标区(右侧), 不接管

        bool _prevDown;
        bool _debugOnce;
        float _lastFire = -9f;
        float _snapSpeed = -1f;
        float _snapUntil = -1f;
        float _lastLog = -999f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!PortMobileGate.Active) return;   // v1.92: 桌面 WebGL 用原版 Esc / Space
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

                // 保险: 原版 ▶ 与文字同属一个按钮, 若它仍把这次点击当速度切换, 立刻还原
                if (_snapUntil > 0f && Time.unscaledTime < _snapUntil)
                {
                    var wm2 = WorldManager.instance;
                    if (wm2 != null && !Mathf.Approximately(wm2.SpeedUp, _snapSpeed))
                    {
                        PortLog.Write(Tag + "拦下误触速度切换 " + wm2.SpeedUp + " -> " + _snapSpeed);
                        wm2.SpeedUp = _snapSpeed;
                    }
                }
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

            // 原版这一整条时间栏(文字+▶)是一个 CustomButton, 所以必须按几何切一刀:
            // 左边(文字)归我们进暂停, 右边 11%(▶图标)留给原版速度循环。
            var btn = gc.GameSpeedButton;
            var r = btn != null ? ScreenRect(btn.transform as RectTransform) : null;
            if (r == null)
            {
                var cell = ScreenRect(gc.TimeRect);
                r = cell;
            }
            if (r == null) return false;

            Rect v = r.Value;
            float cut = v.width * IconZoneFrac;
            var textZone = Rect.MinMaxRect(v.xMin - PadPx, v.yMin - PadPx, v.xMax - cut, v.yMax + PadPx);
            if (!textZone.Contains(screenPos)) return false;

            if (!_debugOnce)
            {
                _debugOnce = true;
                PortLog.Write(Tag + "时间栏 rect=" + v + " 文字区=" + textZone + " 屏=" + Screen.width + "x" + Screen.height);
            }
            return true;
        }

        void Fire()
        {
            try
            {
                var wm = WorldManager.instance;
                if (wm == null) return;
                if (Time.unscaledTime - _lastFire < 0.4f) return;   // 同一次触摸只算一下
                _lastFire = Time.unscaledTime;
                _snapSpeed = wm.SpeedUp;
                _snapUntil = Time.unscaledTime + 1.0f;
                wm.TogglePause();     // 原版: Paused → SetScreen<PauseScreen>(); 再点则回 Playing
                PortLog.Write(Tag + "轻点时间格 → TogglePause(), GameState=" + wm.CurrentGameState + " 原速度=" + _snapSpeed);
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "TogglePause 失败 " + e.GetType().Name + " " + e.Message);
            }
        }
    }
}
#endif
