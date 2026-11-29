using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem.EnhancedTouch;

namespace StacklandsPort
{
    /// <summary>
    /// v1.02 诊断: 手指按下时, 用和 UGUI 完全相同的 RaycastAll 复算一次命中,
    /// 把「按在哪 → 命中谁 → 画布缩放」写进日志。目的不是修, 是把"点不准/要多点几下"
    /// 从猜测变成证据: 若命中栈顶不是看到的按钮, 就是坐标/遮挡问题; 若命中栈正确但点击无效,
    /// 就是事件模块/阈值问题。
    /// 只在采样期内记录(前 40 次按下), 不打性能。
    /// </summary>
    public class PortTouchDiag : MonoBehaviour
    {
        const string Tag = "[TouchDiag]";
        static PortTouchDiag _inst;
        int _n;
        bool _ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("[PortTouchDiag]");
            Object.DontDestroyOnLoad(go);
            _inst = go.AddComponent<PortTouchDiag>();
        }

        bool _verbose;

        void Start()
        {
            // v1.12: 默认闭嘴 —— 每次按下都要 FindObjectsOfTypeAll<Canvas> + RaycastAll + 拼字符串,
            //   正是"点起来发飘"的一部分。需要取证时在 persistentDataPath 放 port_touch_diag.txt 即可。
            try { _verbose = System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "port_touch_diag.txt")); } catch { }
            if (!_verbose) { enabled = false; return; }
            try { EnhancedTouchSupport.Enable(); _ready = true; }
            catch (System.Exception e) { PortLog.Write(Tag + "EnhancedTouch 不可用 " + e.GetType().Name); }
        }

        void Update()
        {
            if (!_ready || _n >= 40) return;
            try
            {
                var touches = UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches;
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    if (t.phase != UnityEngine.InputSystem.TouchPhase.Began) continue;
                    _n++;
                    LogHit(t.screenPosition, t.finger.index);
                }
            }
            catch (System.Exception e) { _ready = false; PortLog.Write(Tag + "轮询失败 " + e.GetType().Name); }
        }

        void LogHit(Vector2 pos, int finger)
        {
            var es = EventSystem.current;
            if (es == null) { PortLog.Write(Tag + "无 EventSystem"); return; }

            var sb = new StringBuilder();
            sb.Append("按下 ").Append(Mathf.RoundToInt(pos.x)).Append(",").Append(Mathf.RoundToInt(pos.y))
              .Append(" f").Append(finger).Append(" screen=").Append(Screen.width).Append("x").Append(Screen.height)
              .Append(" dpi=").Append(Mathf.RoundToInt(Screen.dpi))
              .Append(" drag=").Append(es.pixelDragThreshold);

            var canvases = Resources.FindObjectsOfTypeAll<Canvas>();
            for (int i = 0; i < canvases.Length && i < 3; i++)
            {
                var c = canvases[i];
                if (c == null || !c.isActiveAndEnabled || c.renderMode == RenderMode.WorldSpace) continue;
                var rt = c.transform as RectTransform;
                sb.Append(" | ").Append(c.name).Append(" mode=").Append(c.renderMode)
                  .Append(" scale=").Append(c.scaleFactor.ToString("F3"))
                  .Append(" rect=").Append(rt != null ? Mathf.RoundToInt(rt.rect.width) + "x" + Mathf.RoundToInt(rt.rect.height) : "?")
                  .Append(c.renderMode == RenderMode.ScreenSpaceCamera && c.worldCamera != null
                      ? " camViewport=" + c.worldCamera.pixelRect.ToString() : "");
                break;
            }

            var ped = new PointerEventData(es) { position = pos, pointerId = finger };
            var list = new List<RaycastResult>();
            es.RaycastAll(ped, list);

            sb.Append(" | 命中 ").Append(list.Count).Append(" 个:");
            for (int i = 0; i < list.Count && i < 4; i++)
            {
                var r = list[i];
                sb.Append(" [").Append(r.depth).Append("]")
                  .Append(r.gameObject != null ? r.gameObject.name : "null");
                if (r.gameObject != null)
                {
                    var g = r.gameObject.GetComponent<Graphic>();
                    if (g != null) sb.Append("(").Append(g.GetType().Name).Append(g.raycastTarget ? "" : "/noTarget").Append(")");
                    var b = r.gameObject.GetComponentInParent<Button>();
                    var s = r.gameObject.GetComponentInParent<Slider>();
                    var sr = r.gameObject.GetComponentInParent<ScrollRect>();
                    if (b != null) sb.Append("{Button:").Append(b.name).Append(b.interactable ? "" : ":!interact").Append("}");
                    if (s != null) sb.Append("{Slider:").Append(s.name).Append("}");
                    if (sr != null) sb.Append("{ScrollRect:").Append(sr.name).Append("}");
                }
            }
            PortLog.Write(Tag + " " + sb);

            // 在命中栈顶挂一个点击探针: 若松手后 0.4s 内没有 Click 日志, 就是"命中对但 click 没派发"
            if (list.Count > 0)
            {
                var top = list[0].gameObject;
                if (top != null)
                {
                    var probe = top.GetComponent<ClickProbe>();
                    if (probe == null) probe = top.AddComponent<ClickProbe>();
                    probe.Arm();
                }
            }
        }
    }

    /// <summary>接管一次 IPointerClickHandler, 只用来证明"事件到底有没有派发到控件"。</summary>
    public class ClickProbe : MonoBehaviour, IPointerClickHandler
    {
        bool _armed; int _n;
        public void Arm() { _armed = true; }
        public void OnPointerClick(PointerEventData eventData)
        {
            if (!_armed) return;
            _armed = false;
            _n++;
            PortLog.Write("[TouchDiag] Click 已派发 → " + gameObject.name + " #" + _n);
        }
    }
}
