using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace StacklandsPort
{
    /// <summary>
    /// v1.03: 把「Input System 触摸」翻译成「PC 版 UI 一直在用的鼠标语义」。
    ///
    /// 原版 UI 是按桌面鼠标写的(StandaloneInputModule 那套): 按下=左键按下、拖动=按住移动、
    /// 抬起=左键抬起。InputSystemUIInputModule 走的是 pointer 语义, 在真机上过滑条/多点几下
    /// 才能生效的手感就是这么来的。这里直接给 StandaloneInputModule 喂一份自建 BaseInput:
    /// 单指 → 鼠标左键 + 屏幕坐标, 且抬手后坐标保留(否则 click 会落在 0,0)。
    /// </summary>
    public class PortBaseInput : BaseInput
    {
        Vector2 _last;
        static Touchscreen Ts => Touchscreen.current;
        static Mouse Ms => Mouse.current;

        static bool Pressed
        {
            get
            {
                var ts = Ts;
                if (ts != null && ts.primaryTouch.press.isPressed) return true;
                var m = Ms;
                return m != null && m.leftButton.isPressed;
            }
        }

        public override bool mousePresent { get { return true; } }
        public override bool touchSupported { get { return false; } }   // 只走鼠标路径, 与原版 UI 完全一致

        public override Vector2 mousePosition
        {
            get
            {
                var ts = Ts;
                if (ts != null)
                {
                    var t = ts.primaryTouch;
                    if (Pressed || t.press.wasReleasedThisFrame) _last = t.position.ReadValue();
                }
                else
                {
                    var m = Ms;
                    if (m != null) _last = m.position.ReadValue();
                }
                // 手指抬起后仍是最后位置, 保证 click 命中抬起点
                return _last;
            }
        }

        public override bool GetMouseButtonDown(int button)
        {
            if (button != 0) return false;
            var ts = Ts;
            if (ts != null && ts.primaryTouch.press.wasPressedThisFrame) return true;
            var m = Ms;
            return m != null && m.leftButton.wasPressedThisFrame;
        }

        public override bool GetMouseButtonUp(int button)
        {
            if (button != 0) return false;
            var ts = Ts;
            if (ts != null && ts.primaryTouch.press.wasReleasedThisFrame) return true;
            var m = Ms;
            return m != null && m.leftButton.wasReleasedThisFrame;
        }

        public override bool GetMouseButton(int button)
        {
            return button == 0 && Pressed;
        }

        public override int touchCount { get { return 0; } }
        public override Touch GetTouch(int index) { return new Touch(); }
    }

    /// <summary>PointerInputModule 通过虚方法取输入源, 换成我们的单指→鼠标桥。</summary>
    public class PortStandaloneInputModule : StandaloneInputModule
    {
        readonly PortBaseInput _bridge = new PortBaseInput();
        protected override BaseInput GetBaseInput() { return _bridge; }
    }
}
