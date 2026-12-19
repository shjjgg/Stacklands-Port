// PortTouchCore.cs — v1.31 触屏链路重写
//
// 原版就是用 InputSystem + EnhancedTouch 做手机输入的(InputController.cs 里
// EnhancedTouchSupport.Enable() 后遍历 Touch.activeTouches -> UserInput)。
// 端口最早为了救 cimgui 的鼠标输入, 额外合成了一套"虚拟鼠标", 结果同一根手指
// 会同时产生 MouseId 和 TouchId 两条 UserInput:
//   · InputController.InputCount 变 2 -> GameCamera 当成双指捏合, 单指拖不动画布;
//   · 长按 0.45s 被判成右键 -> 拖卡中途变成右键行为;
//   · CustomButton 里 IsUsingMouse && MouseIsDragging 分支乱跳 -> 按钮偶发失灵。
// 这个文件负责: ①把"一个手指到底进了几条输入"直接记进日志(反射读 InputController);
//   ②按屏幕密度把 ScrollRect 的滚动灵敏度/惯性调成手机手感;
//   ③不再做任何输入合成, 只观察。
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StacklandsPort
{
    public class PortTouchCore : MonoBehaviour
    {
        const string Tag = "[Touch]";
        static bool _booted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_booted) return;
            if (!PortMobileGate.Active) return;   // v1.92: 桌面 WebGL 无触屏
            _booted = true;
            var go = new GameObject("[PortTouchCore]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PortTouchCore>();
        }

        readonly HashSet<int> _srTuned = new HashSet<int>();
        float _nextScan;
        int _scanRound;
        float _nextPressLog;
        bool _pressedLast;

        object _ic;
        PropertyInfo _icCount, _icScheme, _icSchemeIsTouch;

        void Start()
        {
            var ts = Touchscreen.current;
            int enh = -1;
            try { enh = UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches.Count; } catch { }
            PortLog.Write(Tag + "设备 Touchscreen=" + (ts != null)
                + " Mouse=" + (Mouse.current != null)
                + " Keyboard=" + (Keyboard.current != null)
                + " EnhancedTouch.activeTouches=" + enh
                + " dpi=" + Screen.dpi + " screen=" + Screen.width + "x" + Screen.height);
            _nextScan = Time.unscaledTime + 2f;
        }

        void Update()
        {
            WatchPress();
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + (_scanRound < 8 ? 2f : 15f);
            _scanRound++;
            try { TuneScroll(); } catch (Exception e) { PortLog.Write(Tag + "滚动调优失败 " + e.GetType().Name); }
        }

        // 一根手指按下时, 游戏侧到底收到了几条输入 —— 这是"触屏难用"的第一性判据。
        void WatchPress()
        {
            var ts = Touchscreen.current;
            bool pressed = false;
            Vector2 pos = Vector2.zero;
            if (ts != null)
            {
                for (int i = 0; i < ts.touches.Count; i++)
                {
                    if (ts.touches[i].press.wasPressedThisFrame)
                    {
                        pressed = true;
                        pos = ts.touches[i].position.ReadValue();
                        break;
                    }
                }
            }
            if (pressed && !_pressedLast && Time.unscaledTime >= _nextPressLog)
            {
                _nextPressLog = Time.unscaledTime + 2f;
                EnsureIc();
                string ic = "n/a";
                try
                {
                    if (_ic != null)
                    {
                        ic = "InputCount=" + (_icCount != null ? _icCount.GetValue(_ic)?.ToString() : "?");
                        if (_icScheme != null) ic += " scheme=" + _icScheme.GetValue(_ic);
                        if (_icSchemeIsTouch != null) ic += " isTouch=" + _icSchemeIsTouch.GetValue(_ic);
                    }
                }
                catch { }
                int enh = -1;
                try { enh = UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches.Count; } catch { }
                PortLog.Write(Tag + "按下 " + Mathf.RoundToInt(pos.x) + "," + Mathf.RoundToInt(pos.y)
                    + " | " + ic + " | EnhancedTouch=" + enh);
            }
            _pressedLast = pressed;
        }

        void EnsureIc()
        {
            if (_ic != null) return;
            try
            {
                var t = typeof(GameCard).Assembly.GetType("InputController");
                if (t == null) return;
                var inst = t.GetProperty("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (inst != null) _ic = inst.GetValue(null);
                if (_ic == null)
                {
                    var fld = t.GetField("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (fld != null) _ic = fld.GetValue(null);
                }
                if (_ic == null) PortLog.Write(Tag + "InputController 实例取不到(类型=" + t.FullName + ")");
                _icCount = t.GetProperty("InputCount", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _icScheme = t.GetProperty("CurrentScheme", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _icSchemeIsTouch = t.GetProperty("CurrentSchemeIsTouch", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch { }
        }

        // 手机上手指数远小于鼠标指针的像素行程, ScrollRect 默认灵敏度在 480dpi 屏上
        // 等于"手指划 10cm 列表才走一屏", 这里按 dp 放大到 1.0~2.2 并把惯性打开。
        void TuneScroll()
        {
            float dp = Screen.dpi > 0f ? Screen.dpi / 160f : 1f;
            float sens = Mathf.Clamp(dp * 0.7f, 1f, 2.2f);
            var all = UnityEngine.Object.FindObjectsOfType<ScrollRect>(true);
            int tuned = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var sr = all[i];
                if (sr == null) continue;
                int id = sr.GetInstanceID();
                if (_srTuned.Contains(id)) continue;
                bool canScroll = (sr.vertical && sr.content != null && sr.viewport != null)
                    || (sr.horizontal && sr.content != null && sr.viewport != null);
                if (!canScroll) continue;
                bool changed = false;
                if (sr.scrollSensitivity < sens) { sr.scrollSensitivity = sens; changed = true; }
                if (!sr.inertia) { sr.inertia = true; changed = true; }
                if (sr.decelerationRate < 0.1f) { sr.decelerationRate = 0.135f; changed = true; }
                if (changed)
                {
                    _srTuned.Add(id);
                    tuned++;
                }
            }
            if (tuned > 0)
                PortLog.Write(Tag + "滚动灵敏度 +" + tuned + " 个 ScrollRect(sens=" + sens.ToString("F2") + " inertia=on)");
        }
    }
}
