using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StacklandsPort
{
    /// <summary>
    /// v1.03「直接改判定」: 手指落在按钮外一点点(小按钮/高 DPI 屏很常见)时,
    /// UGUI 的命中栈里只有背景板, 于是点击彻底丢失。
    /// 这里在前 40 次触摸上做一次容差判定: 若命中栈里没有任何可交互控件,
    /// 就在 32 个布局单位(≈1.9mm@480dpi)内找最近的 Button/Slider/Scrollbar/Toggle,
    /// 直接派发 pointerDown/Up/Click; Slider/Scrollbar 额外按落点设置数值(点哪跳哪)。
    /// 只补"本来会丢"的点击, 不影响正常命中路径与拖拽。
    /// </summary>
    public class PortTapAssist : MonoBehaviour
    {
        const string Tag = "[TapAssist]";
        const float Pad = 32f;
        const float MaxMove = 28f;
        const float MaxHold = 0.7f;

        static PortTapAssist _inst;
        bool _ready;
        int _n;

        bool _armed; Vector2 _downPos; float _downTime; Component _cand;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("[PortTapAssist]");
            Object.DontDestroyOnLoad(go);
            _inst = go.AddComponent<PortTapAssist>();
        }

        void Start()
        {
            try { UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Enable(); _ready = true; }
            catch (System.Exception e) { PortLog.Write(Tag + "EnhancedTouch 不可用 " + e.GetType().Name); }
        }

        void Update()
        {
            if (!_ready || _n >= 40 || EventSystem.current == null) return;
            try
            {
                var active = UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches;
                for (int i = 0; i < active.Count; i++)
                {
                    var t = active[i];
                    if (t.finger.index != 0) continue;
                    var phase = t.phase;
                    if (phase == UnityEngine.InputSystem.TouchPhase.Began) Begin(t.screenPosition);
                    else if (phase == UnityEngine.InputSystem.TouchPhase.Ended) End(t.screenPosition);
                }
            }
            catch { _ready = false; }
        }

        void Begin(Vector2 pos)
        {
            _armed = false; _cand = null;
            if (TopmostInteractive(pos) != null) return;      // 正常命中已落在控件上, 不插手
            _cand = NearestInteractive(pos, out float d);
            if (_cand == null) return;
            _armed = true; _downPos = pos; _downTime = Time.unscaledTime;
            _n++;
            PortLog.Write(Tag + " 容差接管 " + _cand.name + " d=" + Mathf.RoundToInt(d));
        }

        void End(Vector2 pos)
        {
            if (!_armed) { _armed = false; return; }
            _armed = false;
            if (_cand == null) return;
            if ((pos - _downPos).magnitude > MaxMove || Time.unscaledTime - _downTime > MaxHold) return;

            var es = EventSystem.current;
            var go = _cand.gameObject;
            var ped = new PointerEventData(es)
            {
                position = pos, pressPosition = _downPos, pointerId = 0,
                button = PointerEventData.InputButton.Left,
                clickCount = 1, clickTime = Time.unscaledTime
            };

            var s = _cand as Slider;
            if (s != null) { SetSlider(s, ped); }
            var sb = _cand as Scrollbar;
            if (sb != null) { SetScrollbar(sb, ped); }

            ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerClickHandler);
            PortLog.Write(Tag + " 已派发 " + go.name);
        }

        static Component TopmostInteractive(Vector2 pos)
        {
            var es = EventSystem.current;
            if (es == null) return null;
            var ped = new PointerEventData(es) { position = pos };
            var list = new List<RaycastResult>();
            es.RaycastAll(ped, list);
            for (int i = 0; i < list.Count; i++)
            {
                var sel = list[i].gameObject != null ? list[i].gameObject.GetComponentInParent<Selectable>() : null;
                if (sel != null && sel.IsInteractable()) return sel;
            }
            return null;
        }

        static Camera CamOf(RectTransform rt)
        {
            var c = rt.GetComponentInParent<Canvas>();
            if (c == null) return null;
            var root = c.rootCanvas;
            return root.renderMode == RenderMode.ScreenSpaceCamera ? root.worldCamera : null;
        }

        static bool Inflate(RectTransform rt, Vector2 screenPos, float pad, out float distSq)
        {
            distSq = float.MaxValue;
            if (rt == null) return false;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPos, CamOf(rt), out local)) return false;
            var r = rt.rect;
            var e = new Rect(r.xMin - pad, r.yMin - pad, r.width + 2f * pad, r.height + 2f * pad);
            distSq = (local - r.center).sqrMagnitude;
            return e.Contains(local);
        }

        static Component NearestInteractive(Vector2 pos, out float best)
        {
            best = float.MaxValue;
            Component pick = null;
            var all = Resources.FindObjectsOfTypeAll<Selectable>();
            for (int i = 0; i < all.Length; i++)
            {
                var sel = all[i];
                if (sel == null || !sel.isActiveAndEnabled || !sel.IsInteractable()) continue;
                var rt = sel.transform as RectTransform;
                if (rt == null) continue;
                float d;
                if (!Inflate(rt, pos, Pad, out d)) continue;
                if (d < best) { best = d; pick = sel; }
            }
            return pick;
        }

        static void SetSlider(Slider s, PointerEventData ped)
        {
            var rt = s.transform as RectTransform;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, ped.position, CamOf(rt), out local)) return;
            var r = rt.rect;
            float f;
            switch (s.direction)
            {
                case Slider.Direction.LeftToRight: f = Mathf.InverseLerp(r.xMin, r.xMax, local.x); break;
                case Slider.Direction.RightToLeft: f = 1f - Mathf.InverseLerp(r.xMin, r.xMax, local.x); break;
                case Slider.Direction.BottomToTop: f = Mathf.InverseLerp(r.yMin, r.yMax, local.y); break;
                default: f = 1f - Mathf.InverseLerp(r.yMin, r.yMax, local.y); break;
            }
            s.normalizedValue = Mathf.Clamp01(f);
        }

        static void SetScrollbar(Scrollbar b, PointerEventData ped)
        {
            var rt = b.transform as RectTransform;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, ped.position, CamOf(rt), out local)) return;
            var r = rt.rect;
            float f;
            switch (b.direction)
            {
                case Scrollbar.Direction.LeftToRight: f = Mathf.InverseLerp(r.xMin, r.xMax, local.x); break;
                case Scrollbar.Direction.RightToLeft: f = 1f - Mathf.InverseLerp(r.xMin, r.xMax, local.x); break;
                case Scrollbar.Direction.BottomToTop: f = Mathf.InverseLerp(r.yMin, r.yMax, local.y); break;
                default: f = 1f - Mathf.InverseLerp(r.yMin, r.yMax, local.y); break;
            }
            b.value = Mathf.Clamp01(f);
        }
    }
}
