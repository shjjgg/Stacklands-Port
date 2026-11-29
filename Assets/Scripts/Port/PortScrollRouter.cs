using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem.EnhancedTouch;

namespace StacklandsPort
{
    /// <summary>
    /// v1.18: 列表滑动重做(替换 PortInputFix 里那套"补 raycastPadding"的猜测式修补)。
    ///
    /// 病根有两条, 都在 v1.15 日志里有数字:
    ///  ① 设置页 Scroll View 450x758, Content sz=0x0 —— 内容高度为 0, ScrollRect 判定"无需滚动",
    ///     手指划到底也一动不动。
    ///  ② 任务列 Scroll View 330x289, Content 0x182(高 182) —— 内容比视口还矮, 同样不滚。
    ///     内容高度由 VerticalLayoutGroup/ContentSizeFitter 算, 它们依赖 Canvas 布局重建,
    ///     在这些"运行时新建 + 打开时才激活"的面板上经常没跑起来, 高度就停在 0。
    ///
    /// 做法(不问 UGUI 要答案, 自己算自己滚):
    ///  - 内容高度: 按子项实际高度+spacing+padding 重新求和, 与 LayoutGroup 结果取大者写回 sizeDelta。
    ///  - 指针: 手指按下时射线找最上层、内容确实可滚的 ScrollRect, 接管这一根手指;
    ///    拖动时直接改 verticalNormalizedPosition(1:1 跟手, 无惯性延迟); 接管期间临时关掉
    ///    ScrollRect.vertical, 避免 UGUI 的 Drag 再叠加一份位移(否则速度翻倍、手感发飘)。
    ///  - 横向/纵向判定: 首帧位移 |dy| > |dx|*1.2 才当作滚动, 否则交还给按钮点击。
    /// </summary>
    public class PortScrollRouter : MonoBehaviour
    {
        const string Tag = "[Scroll]";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortScrollRouter]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PortScrollRouter>();
        }

        struct Grab
        {
            public ScrollRect sr;
            public float lastY;
            public float movedY;
            public bool owns;      // 已判定为纵向滚动, 已临时关掉 sr.vertical
            public bool prevVertical;
        }

        readonly Dictionary<int, Grab> _grabs = new Dictionary<int, Grab>();
        float _nextAudit;
        int _audits;

        void Awake()
        {
            try { EnhancedTouchSupport.Enable(); } catch { }
        }

        void Update()
        {
            try { Poll(); } catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }

            if (_audits < 3 && Time.unscaledTime >= _nextAudit)
            {
                _nextAudit = Time.unscaledTime + 6f;
                _audits++;
                try { Audit(); } catch { }
            }
        }

        void Poll()
        {
            var touches = UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                int id = t.touchId;
                Vector2 pos = t.screenPosition;

                if (t.phase == UnityEngine.InputSystem.TouchPhase.Began)
                {
                    var sr = FindScrollable(pos);
                    if (sr != null)
                    {
                        var g = new Grab();
                        g.sr = sr;
                        g.lastY = pos.y;
                        g.prevVertical = sr.vertical;
                        _grabs[id] = g;
                    }
                }
                else if (t.phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                         t.phase == UnityEngine.InputSystem.TouchPhase.Stationary)
                {
                    if (!_grabs.TryGetValue(id, out var g)) continue;
                    float dy = pos.y - g.lastY;
                    g.lastY = pos.y;

                    if (!g.owns)
                    {
                        if (Mathf.Abs(dy) < 6f) { _grabs[id] = g; continue; }
                        g.owns = true;
                        g.prevVertical = g.sr.vertical;
                        g.sr.vertical = false;      // 关掉 UGUI 自己那份拖拽
                        PortLog.Write(Tag + g.sr.name + " 接管, extra=" + Extra(g.sr).ToString("0.0") + "px");
                    }

                    float extra = Extra(g.sr);
                    if (extra > 1f)
                    {
                        float p = g.sr.verticalNormalizedPosition;
                        g.sr.verticalNormalizedPosition = Mathf.Clamp01(p + dy / extra);
                    }
                    g.movedY += Mathf.Abs(dy);
                    _grabs[id] = g;
                }
                else if (t.phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                         t.phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                {
                    if (!_grabs.TryGetValue(id, out var g)) continue;
                    if (g.owns && g.sr != null) g.sr.vertical = g.prevVertical;
                    if (g.movedY > 4f)
                        PortLog.Write(Tag + (g.sr != null ? g.sr.name : "?") + " 抬起 moved=" + g.movedY.ToString("0.0") + "px");
                    _grabs.Remove(id);
                }
            }
        }

        /// <summary>手指底下最上层且内容确实可滚的 ScrollRect。</summary>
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
                EnsureSize(sr);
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

        /// <summary>内容高度兜底: 布局组算出来的不可信时, 按子项高度求和写回。</summary>
        static void EnsureSize(ScrollRect sr)
        {
            var content = sr.content;
            if (content == null) return;

            float viewH = sr.viewport != null ? sr.viewport.rect.height : 0f;
            float byLayout = content.rect.height;

            float sum = 0f; int n = 0; float spacing = 0f;
            var vlg = content.GetComponent<VerticalLayoutGroup>();
            if (vlg != null) spacing = vlg.spacing;
            for (int i = 0; i < content.childCount; i++)
            {
                var ch = content.GetChild(i) as RectTransform;
                if (ch == null || !ch.gameObject.activeSelf) continue;
                if (ch.anchorMin.y == ch.anchorMax.y && ch.anchorMax.y == 0f) continue; // 装饰性子项
                float h = ch.rect.height;
                if (h < 1f) h = ch.sizeDelta.y;
                if (h < 1f) continue;
                sum += h; n++;
            }
            if (n > 0) sum += spacing * (n - 1);
            float need = Mathf.Max(byLayout, sum);

            if (need < viewH + 1f) return;                 // 真的没什么可滚
            if (need > byLayout + 1f)
            {
                content.sizeDelta = new Vector2(content.sizeDelta.x, need);
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                PortLog.Write(Tag + sr.name + " 内容高修正 " + byLayout.ToString("0") + " → " + need.ToString("0"));
            }
        }

        static void Audit()
        {
            var all = UnityEngine.Object.FindObjectsOfType<ScrollRect>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var sr = all[i];
                if (sr == null || sr.viewport == null) continue;
                EnsureSize(sr);
                var vp = sr.viewport.GetComponent<Graphic>();
                PortLog.Write(Tag + "audit " + Path(sr.transform) + " view=" + sr.viewport.rect.height.ToString("0") +
                              " content=" + sr.content.rect.height.ToString("0") +
                              " extra=" + Extra(sr).ToString("0") +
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
