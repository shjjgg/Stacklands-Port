// PortDebugHotkey.cs — 仅调试版编译 (定义 PORT_DEBUG_UI 时生效)
// 原版 DebugScreen 的开门条件是 F1 + K + O 同时按下 (WorldManager.DebugUpdate),
// 手机上没键盘, 这里用"三指连续点三下"映射到同一条路径: 只做 SetActive + DebugScreenOpened=true,
// 不改 GameScripts.dll 的任何逻辑。
#if PORT_DEBUG_UI
using UnityEngine;

namespace StacklandsPort
{
    public static class PortDebugHotkey
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var go = new GameObject("[PortDebugHotkey]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<PortDebugHotkeyBehaviour>();
        }
    }

    public class PortDebugHotkeyBehaviour : MonoBehaviour
    {
        const string Tag = "[DebugUI] ";
        int _taps;
        float _windowStart;
        bool _wasTouching;

        void Update()
        {
            bool touching = Input.touchCount == 3;
            if (touching && !_wasTouching)
            {
                if (_taps == 0 || Time.unscaledTime - _windowStart > 1.5f)
                {
                    _taps = 0;
                    _windowStart = Time.unscaledTime;
                }
                _taps++;
                if (_taps >= 3)
                {
                    _taps = 0;
                    Toggle();
                }
            }
            _wasTouching = touching;
        }

        static void Toggle()
        {
            var gs = GameScreen.instance;
            if (gs == null) { PortLog.Write(Tag + "GameScreen.instance 为空"); return; }
            var ds = gs.GetDebugComponent();
            if (ds == null) { PortLog.Write(Tag + "DebugScreen 组件缺失"); return; }

            bool open = !ds.gameObject.activeInHierarchy;
            ds.gameObject.SetActive(open);
            if (WorldManager.instance != null) WorldManager.instance.DebugScreenOpened = true;
            PortLog.Write(Tag + (open ? "打开" : "关闭") + " 调试面板");
        }
    }
}
#endif
