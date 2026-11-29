using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StacklandsPort
{
    /// <summary>
    /// v0.69: UI 指针事件的病灶。
    /// 工程已切到 Input System 包, 旧版 UnityEngine.Input 被禁用(日志里那条
    /// "旧版 Input 不可用(InvalidOperationException)")。而 EventSystem 上挂的还是
    /// StandaloneInputModule —— 它每帧去读旧 Input, 直接抛异常, 结果 UI 拿不到
    /// pointer down/drag, ScrollRect 永远收不到拖拽: 任务栏就滑不动。
    /// 做法: 运行时把它换成 InputSystemUIInputModule 并赋默认 action。
    /// </summary>
    public class PortInputFix : MonoBehaviour
    {
        const string Tag = "[Input]";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortInputFix]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PortInputFix>();
        }

        float _t; bool _done; int _kick; float _next;

        void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (!_done)
            {
                if (_t < 0.8f) return;
                _done = true;
                try { Fix(); } catch (Exception e) { PortLog.Write(Tag + "失败 " + e.GetType().Name + " " + e.Message); }
                try { FixScroll(true); } catch (Exception e) { PortLog.Write(Tag + "Scroll 失败 " + e.Message); }
                try { FixTouch(true); } catch (Exception e) { PortLog.Write(Tag + "Touch 失败 " + e.Message); }
                _next = Time.unscaledTime + 2f;
                return;
            }
            // 面板/任务栏是运行时新建的, 前 80 秒每 2 秒补扫一遍, 之后停手
            if (_kick < 40 && Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + 2f;
                _kick++;
                try { FixScroll(false); } catch { }
                try { FixTouch(false); } catch { }
            }
        }

        // v1.01: 手机上手感差的第二个病因 —— 命中判定按桌面尺寸算。
        //  ① pixelDragThreshold 默认 10px: 高 DPI 屏上手指抖动就超过阈值, 轻点被判成拖拽,
        //     Slider 会先"抓住把手"再滑, 点击经常吞掉 → 按 DPI 放到约 3mm。
        //  ② UGUI 的命中区等于 Graphic 的矩形, 滚动条把手/小按钮只有十几 px, 指腹很难压准
        //     → 给可交互 Graphic 加负 raycastPadding(向外扩 hit 区, 不改任何视觉)。
        //  ③ ScrollRect 的 viewport 若没有 raycastTarget 的 Graphic, 空白处按下不产生拖拽
        //     → 补一张全透明 Image 当拖拽承接面。
        static void FixTouch(bool log)
        {
            var es = EventSystem.current;
            if (es == null) return;

            float dpi = Screen.dpi > 0f ? Screen.dpi : 160f;
            int drag = Mathf.Clamp(Mathf.RoundToInt(dpi * 0.110f), 40, 180);  // ≈2.8mm@480dpi=53px
            if (es.pixelDragThreshold < drag)
            {
                PortLog.Write(Tag + "pixelDragThreshold " + es.pixelDragThreshold + " → " + drag);
                es.pixelDragThreshold = drag;
            }

            // StandaloneInputModule 没有 deselectOnBackgroundClick, 原版行为即背景点击取消选择, 保持默认

            // 统一向外扩 12 个布局单位(≈半指宽), 只扩射线命中, 不动渲染
            float pad = 12f;
            int padded = 0;
            var buttons = UnityEngine.Object.FindObjectsOfType<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = buttons[i];
                if (b == null) continue;
                if (PadGraphic(b.targetGraphic, pad)) padded++;
            }

            var sliders = UnityEngine.Object.FindObjectsOfType<Slider>(true);
            for (int i = 0; i < sliders.Length; i++)
            {
                var s = sliders[i];
                if (s == null || s.handleRect == null) continue;
                if (PadGraphic(s.handleRect.GetComponent<Graphic>(), pad)) padded++;
                // 轨道本身也接受点击(点哪跳哪), 原版是拖把手为主
                if (s.fillRect != null && PadGraphic(s.fillRect.GetComponent<Graphic>(), pad * 0.5f)) padded++;
            }

            var bars = UnityEngine.Object.FindObjectsOfType<Scrollbar>(true);
            for (int i = 0; i < bars.Length; i++)
            {
                var sb = bars[i];
                if (sb == null || sb.handleRect == null) continue;
                if (PadGraphic(sb.handleRect.GetComponent<Graphic>(), pad)) padded++;
            }

            var scrolls = UnityEngine.Object.FindObjectsOfType<ScrollRect>(true);
            for (int i = 0; i < scrolls.Length; i++)
            {
                var sr = scrolls[i];
                if (sr == null || sr.viewport == null) continue;
                var g = sr.viewport.GetComponent<Graphic>();
                if (g == null)
                {
                    var img = sr.viewport.gameObject.AddComponent<Image>();
                    img.color = new Color(0f, 0f, 0f, 0f);
                    img.raycastTarget = true;
                    g = img;
                }
                else if (!g.raycastTarget) g.raycastTarget = true;
                if (PadGraphic(g, pad)) padded++;
            }
            if (log) PortLog.Write(Tag + "触摸命中区扩展 " + padded + " 个 Graphic, 拖拽阈值 " + es.pixelDragThreshold + "px");
        }

        static PropertyInfo _padProp;
        static bool PadGraphic(Graphic g, float pad)
        {
            if (g == null) return false;
            try
            {
                if (_padProp == null) _padProp = typeof(Graphic).GetProperty("raycastPadding");
                if (_padProp == null) return false;
                var cur = (Vector4)_padProp.GetValue(g);
                // 不叠加, 取更宽的一份
                _padProp.SetValue(g, new Vector4(Mathf.Min(cur.x, -pad), Mathf.Min(cur.y, -pad),
                                                  Mathf.Min(cur.z, -pad), Mathf.Min(cur.w, -pad)));
                return true;
            }
            catch { return false; }
        }

        static void Fix()
        {
            var es = EventSystem.current;
            if (es == null) { PortLog.Write(Tag + "场景里没有 EventSystem"); return; }

            var legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null && !(legacy is PortStandaloneInputModule))
            {
                UnityEngine.Object.Destroy(legacy);
                PortLog.Write(Tag + "已移除 StandaloneInputModule(它读旧 Input, 每帧抛异常, UI 收不到指针)");
            }

            // v1.03: 不再用 InputSystemUIInputModule(pointer 语义), 换成 PortStandaloneInputModule
            // (StandaloneInputModule 的骨 + 自建 BaseInput), 与原版桌面 UI 的鼠标语义逐位一致。
            var ism = es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            if (ism != null)
            {
                UnityEngine.Object.Destroy(ism);
                PortLog.Write(Tag + "已移除 InputSystemUIInputModule(pointer 语义, 与桌面 UI 不一致)");
            }
            var mine = es.GetComponent<StacklandsPort.PortStandaloneInputModule>();
            if (mine == null) mine = es.gameObject.AddComponent<StacklandsPort.PortStandaloneInputModule>();
            // IsModuleSupported 内部会碰旧 Input(被禁用时会抛), 直接强制激活绕开
            mine.forceModuleActive = true;

            // 场景里出现多个 EventSystem 时, UGUI 只认 EventSystem.current, 其余的也会各自处理指针,
            // 结果是同一个点击被吃两次/被丢 → 表现为"点了没反应、要多点几下"。只留一个。
            var all = UnityEngine.Object.FindObjectsOfType<EventSystem>(true);
            int dup = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var e = all[i];
                if (e == null || e == es) continue;
                if (e.enabled) { e.enabled = false; dup++; }
            }
            if (dup > 0) PortLog.Write(Tag + "禁用重复 EventSystem " + dup + " 个(共 " + all.Length + " 个)");

            // 同一个 EventSystem 上挂多个 BaseInputModule 会双份处理指针
            var mods = es.GetComponents<BaseInputModule>();
            int kept = 0;
            for (int i = 0; i < mods.Length; i++)
            {
                var mm = mods[i];
                if (mm == null) continue;
                if (mm == mine && kept == 0) { kept = 1; continue; }
                PortLog.Write(Tag + "移除多余输入模块 " + mm.GetType().Name);
                UnityEngine.Object.Destroy(mm);
            }
            PortLog.Write(Tag + "已切到 PortStandaloneInputModule(触摸→鼠标左键桥)");
        }

        // 任务栏滑不动的第二种可能: 内容高度算成 0, ScrollRect 认为"不需要滚动"。
        // 先强制重建布局, 高度仍为 0 就按子项高度求和兜底。
        static void FixScroll(bool log)
        {
            var rects = UnityEngine.Object.FindObjectsOfType<ScrollRect>(true);
            int fixedN = 0;
            for (int i = 0; i < rects.Length; i++)
            {
                var sr = rects[i];
                if (sr == null || sr.content == null) continue;
                var rt = sr.content;
                LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
                float before = rt.rect.height;
                if (before < 1f && rt.childCount > 0)
                {
                    float sum = 0f;
                    for (int c = 0; c < rt.childCount; c++)
                    {
                        var ch = rt.GetChild(c) as RectTransform;
                        if (ch == null || !ch.gameObject.activeSelf) continue;
                        sum += ch.rect.height > 1f ? ch.rect.height : ch.sizeDelta.y;
                    }
                    if (sum > 1f)
                    {
                        rt.sizeDelta = new Vector2(rt.sizeDelta.x, sum);
                        LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
                        fixedN++;
                    }
                }
            }
            if (log) PortLog.Write(Tag + "ScrollRect 检查 " + rects.Length + " 个, 高度兜底修正 " + fixedN + " 个");
        }
    }
}
