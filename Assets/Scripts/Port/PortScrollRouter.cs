using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace StacklandsPort
{
    /// <summary>
    /// v1.22: 列表滑动重做第二版。
    ///
    /// v1.18 那版读的是 EnhancedTouch —— 但 v1.18 真机日志里 [Scroll] 一条"接管"都没有,
    /// 只有 audit。查日志第 25 行: 旧版 Input 抛 InvalidOperationException, 说明工程是
    /// "Input System only" 后端; 而 UI 点击正常说明指针事件是活的。既然指针是活的,
    /// 就不再自己猜触摸设备, 直接轮询 InputSystem.Pointer.current(鼠标/触摸同一接口)。
    ///
    /// 病根仍是两条数字:
    ///  ① 设置页选项列表 Content 高度算不出来(ModOptionsScreen content=0 / OptionsScreen 1110 vs 视口 886),
    ///     VerticalLayoutGroup 在这类"运行时新建 + 打开才激活"的面板上没跑起来。
    ///  ② 任务/主意列表 Content 182 / 70, 比视口还矮 —— 子项高度没被布局算出来, 于是既滚不动也看不全。
    ///
    /// 做法:
    ///  - 布局兜底 FixLayout: 自底向上 ForceRebuildLayoutImmediate(子项 → 内容), 再取
    ///    LayoutUtility.GetPreferredHeight; 仍偏小就按锚点类型正确写 sizeDelta(拉伸锚点时是 need-parentH)。
    ///  - 指针: 轮询 Pointer.current, 按下时射线找最上层且 extra>0 的 ScrollRect, 位移超阈值后接管,
    ///    接管期间临时 sr.vertical=false 避免 UGUI 自己再挪一份; 直接改 verticalNormalizedPosition, 1:1 跟手。
    ///  - 卡场自己那个 Screen/Cards/Scroll 明确跳过, 免得抢走拖卡。
    ///  - 每次按下都写一行 [Scroll]指针, 没接管也写, 这样"到底有没有指针"和"要不要滚"一眼可分。
    /// </summary>
    public class PortScrollRouter : MonoBehaviour
    {
        const string Tag = "[Scroll]";
        const float OwnThreshold = 12f;   // 像素; 小于这个当点击

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!PortMobileGate.Active) return;   // v1.92: 桌面 WebGL 用原版 UGUI 滚动
            var go = new GameObject("[PortScrollRouter]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PortScrollRouter>();
        }

        ScrollRect _sr;              // 当前按住的列表
        bool _owning;
        bool _wasPressed;
        bool _prevVertical;
        float _lastY;
        float _movedY;
        Vector2 _downPos;
        float _nextAudit;
        int _audits;

        void Update()
        {
            try { Poll(); } catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }

            if (_audits < 2 && Time.unscaledTime >= _nextAudit)
            {
                _nextAudit = Time.unscaledTime + 6f;
                _audits++;
                try { Audit(); } catch { }
            }
        }

        void Poll()
        {
            var p = Pointer.current;
            if (p == null) return;

            Vector2 pos = p.position.ReadValue();
            bool pressed = p.press.isPressed;

            if (pressed && !_wasPressed)
            {
                _wasPressed = true;
                _downPos = pos;
                _lastY = pos.y;
                _movedY = 0f;
                _owning = false;
                _sr = FindScrollable(pos);
                PortLog.Write(Tag + "指针按下 " + pos.x.ToString("0") + "," + pos.y.ToString("0") +
                              (_sr != null ? (" 命中 " + Name(_sr) + " extra=" + Extra(_sr).ToString("0") + "px")
                                           : " 未命中可滚列表"));
            }
            else if (!pressed && _wasPressed)
            {
                _wasPressed = false;
                if (_owning && _sr != null)
                {
                    _sr.vertical = _prevVertical;
                    PortLog.Write(Tag + Name(_sr) + " 抬起 moved=" + _movedY.ToString("0") + "px");
                }
                _owning = false;
                _sr = null;
            }
            else if (pressed && _sr != null)
            {
                float dy = pos.y - _lastY;
                _lastY = pos.y;

                if (!_owning)
                {
                    if (Mathf.Abs(pos.y - _downPos.y) < OwnThreshold && Mathf.Abs(pos.x - _downPos.x) < OwnThreshold) return;
                    if (Mathf.Abs(pos.y - _downPos.y) <= Mathf.Abs(pos.x - _downPos.x)) { _sr = null; return; } // 横向手势不当滚动
                    _owning = true;
                    _prevVertical = _sr.vertical;
                    _sr.vertical = false;
                    _sr.velocity = Vector2.zero;
                    PortLog.Write(Tag + Name(_sr) + " 接管, extra=" + Extra(_sr).ToString("0") + "px");
                }

                float extra = Extra(_sr);
                if (extra > 1f)
                {
                    float v = _sr.verticalNormalizedPosition;
                    _sr.verticalNormalizedPosition = Mathf.Clamp01(v + dy / extra);
                }
                _movedY += Mathf.Abs(dy);
            }
        }

        static string Name(ScrollRect sr) { return sr != null ? sr.transform.name : "?"; }

        static bool Skip(ScrollRect sr)
        {
            // 卡场那块 ScrollRect 是给拖卡/平移用的, 抢了会跟卡牌拖拽打架
            string s = sr.transform.name;
            return s == "Scroll" || s == "Cards";
        }

        static ScrollRect FindScrollable(Vector2 screen)
        {
            var es = EventSystem.current;
            if (es == null) return null;

            var ped = new PointerEventData(es);
            ped.position = screen;
            var hits = new List<RaycastResult>();
            es.RaycastAll(ped, hits);

            for (int i = 0; i < hits.Count; i++)
            {
                var go = hits[i].gameObject;
                if (go == null) continue;
                var sr = go.GetComponentInParent<ScrollRect>();
                if (sr == null || sr.content == null || sr.viewport == null) continue;
                if (!sr.isActiveAndEnabled || !sr.content.gameObject.activeInHierarchy) continue;
                if (Skip(sr)) continue;
                FixLayout(sr);
                if (Extra(sr) > 1f) return sr;
            }
            return null;
        }

        /// <summary>可滚动距离(内容高 - 视口高), 单位是 viewport 本地像素。</summary>
        static float Extra(ScrollRect sr)
        {
            if (sr == null || sr.content == null || sr.viewport == null) return 0f;
            return sr.content.rect.height - sr.viewport.rect.height;
        }

        /// <summary>
        /// 布局兜底: 子项 → 内容自底向上重建, 再按 PreferredHeight 校正内容高度。
        /// 拉伸锚点下 sizeDelta.y 是"高度 - 父高", 直接写 need 会越修越高, 所以分情况。
        /// </summary>
        static void FixLayout(ScrollRect sr)
        {
            var content = sr.content;
            if (content == null) return;

            for (int i = 0; i < content.childCount; i++)
            {
                var ch = content.GetChild(i) as RectTransform;
                if (ch == null || !ch.gameObject.activeSelf) continue;
                LayoutRebuilder.ForceRebuildLayoutImmediate(ch);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);

            float viewH = sr.viewport != null ? sr.viewport.rect.height : 0f;
            float curH = content.rect.height;
            var fitter = content.GetComponent<ContentSizeFitter>();
            if (fitter != null && fitter.verticalFit == ContentSizeFitter.FitMode.PreferredSize)
                return;   // 内容高度由 Fitter 负责, 再插手会打架
            float need = LayoutUtility.GetPreferredHeight(content);
            if (need < 1f && content.childCount > 0)
            {
                // 没有 LayoutGroup 就按子项高度求和
                float sum = 0f; int n = 0;
                for (int i = 0; i < content.childCount; i++)
                {
                    var ch = content.GetChild(i) as RectTransform;
                    if (ch == null || !ch.gameObject.activeSelf) continue;
                    if (ch.anchorMin.y == ch.anchorMax.y && ch.anchorMax.y == 0f) continue;
                    float h = ch.rect.height;
                    if (h < 1f) h = ch.sizeDelta.y;
                    if (h < 1f) continue;
                    sum += h; n++;
                }
                if (n > 0) need = sum;
            }
            if (need < viewH + 1f) return;
            if (need <= curH + 1f) return;

            bool stretched = !Mathf.Approximately(content.anchorMin.y, content.anchorMax.y);
            float parentH = content.parent is RectTransform pr ? pr.rect.height : 0f;
            float target = stretched ? need - parentH : need;
            content.sizeDelta = new Vector2(content.sizeDelta.x, target);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            PortLog.Write(Tag + Name(sr) + " 内容高修正 " + curH.ToString("0") + " → " +
                          content.rect.height.ToString("0") + " (need=" + need.ToString("0") + " 视口=" + viewH.ToString("0") + ")");
        }

        static void Audit()
        {
            var all = UnityEngine.Object.FindObjectsOfType<ScrollRect>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var sr = all[i];
                if (sr == null || sr.viewport == null) continue;
                FixLayout(sr);
                var vp = sr.viewport.GetComponent<Graphic>();
                PortLog.Write(Tag + "audit " + Path(sr.transform) + " view=" + sr.viewport.rect.height.ToString("0") +
                              " content=" + sr.content.rect.height.ToString("0") +
                              " extra=" + Extra(sr).ToString("0") +
                              " 子项=" + sr.content.childCount +
                              " vertical=" + sr.vertical + " viewportGraphic=" + (vp != null ? vp.GetType().Name : "NULL"));
            }
        }

        static string Path(Transform t)
        {
            string s = t.name;
            for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
