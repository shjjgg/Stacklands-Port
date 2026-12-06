// PortDebugHotkey.cs — 仅调试版编译 (定义 PORT_DEBUG_UI 时生效)
// 原版 DebugScreen 的开门条件是 F1 + K + O 同时按下 (WorldManager.DebugUpdate), 手机上没键盘。
// v1.76-dbg: 进游戏后**默认自动打开**调试面板; 三指点三下仍可随时开关(用来关掉面板正常玩)。
// 只做 SetActive + DebugScreenOpened=true, 不改 GameScripts.dll 任何逻辑。
#if PORT_DEBUG_UI
using System.Collections;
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
        bool _autoOpened;

        IEnumerator Start()
        {
            // GameScreen / WorldManager 在首个场景 Awake 里才建好, 等它们就绪再开面板。
            for (int i = 0; i < 600; i++)
            {
                if (TrySetOpen(true))
                {
                    _autoOpened = true;
                    PortLog.Write(Tag + "调试面板默认已打开");
                    yield break;
                }
                yield return null;
            }
            PortLog.Write(Tag + "默认打开失败: GameScreen/DebugScreen 未就绪");
        }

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

        void Toggle()
        {
            var gs = GameScreen.instance;
            if (gs == null) { PortLog.Write(Tag + "GameScreen.instance 为空"); return; }
            var ds = gs.GetDebugComponent();
            if (ds == null) { PortLog.Write(Tag + "DebugScreen 组件缺失"); return; }
            bool open = !ds.gameObject.activeInHierarchy;
            if (TrySetOpen(open)) PortLog.Write(Tag + (open ? "打开" : "关闭") + " 调试面板");
        }

        static bool TrySetOpen(bool open)
        {
            var gs = GameScreen.instance;
            if (gs == null) return false;
            var ds = gs.GetDebugComponent();
            if (ds == null) return false;
            if (WorldManager.instance == null) return false;
            ds.gameObject.SetActive(open);
            WorldManager.instance.DebugScreenOpened = true;
            return true;
        }
    }
}
#endif
