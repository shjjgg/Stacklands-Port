// PortMobileGate.cs — v1.92: 手机补丁总开关(Android 真机 / 手机浏览器 才套用移植补丁)
//
// 背景: 移植增量(触屏桥、对齐键、速度快捷键、时间栏轻点暂停、分档降画质、关后处理…)是为手机做的。
//       网页版同时会在电脑浏览器打开 —— 那里应该保持原版 PC 体验: 原版键盘按键(WASD/空格/1-2-3/Esc/E/V/Tab/Q…)
//       + 原版鼠标悬停 + 原版界面, 不叠加任何手机补丁。
//
// 判定:
//   Android 真机             → true
//   WebGL 在手机/平板浏览器  → true  (读 navigator.userAgent / maxTouchPoints / pointer:coarse,
//                                    实现见 Assets/Plugins/WebGL/PortMobileProbe.jslib)
//   WebGL 在电脑浏览器       → false (原版 PC 口径)
//   Editor                   → true  (保持安卓口径, 方便本机调试)
namespace StacklandsPort
{
    public static class PortMobileGate
    {
        static int _cached = -1;

        public static bool Active
        {
            get
            {
                if (_cached >= 0) return _cached == 1;
                bool on;
#if UNITY_EDITOR
                on = true;
#elif UNITY_ANDROID
                on = true;
#elif UNITY_WEBGL
                on = WebGLMobileProbe.IsMobileDevice();
#else
                on = false;
#endif
                _cached = on ? 1 : 0;
                return on;
            }
        }
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    /// <summary>浏览器设备探测(JS 侧实现见 Assets/Plugins/WebGL/PortMobileProbe.jslib)。</summary>
    public static class WebGLMobileProbe
    {
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int PortMobile_IsMobileDevice();

        static int _cached = -1;

        public static bool IsMobileDevice()
        {
            if (_cached >= 0) return _cached == 1;
            int v = 0;
            try { v = PortMobile_IsMobileDevice(); }
            catch { v = 0; }
            _cached = v == 1 ? 1 : 0;
            return _cached == 1;
        }
    }
#endif
}