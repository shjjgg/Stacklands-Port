using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StacklandsPort
{
    /// <summary>
    /// v1.41: 主意(Ideas)面板打开后"看不到配方" —— 现场取证 + 布局兜底。
    ///
    /// v1.40 真机日志里已经露出病灶(那行是面板关闭态):
    ///   [Scroll]audit GameScreen/Sidebar/IdeasTab/Scroll View view=289 content=70 extra=-220 子项=0
    ///   IdeasTab act=False sz=340x369
    ///     IdeaParent act=True sz=0x70 pos=0,0
    ///       UnlockBaseIdeas sz=403x37 pos=202,-397
    ///       UnlockIdeas     sz=403x37 pos=202,-438
    /// 即: content 宽 0、高 70, 子项被排到 -397/-438, 而视口只有 289 高 => 全部落在视口外被裁掉。
    /// VerticalLayoutGroup / ContentSizeFitter 在"运行时新建 + 打开才激活"的这块面板上没跑完,
    /// PortScrollRouter 的 FixLayout 只在按下滚动时兜一次, 而且要求 need >= 视口高才动手, 所以没救回来。
    ///
    /// 做法:
    ///  1. 盯 IdeasTab 的 closed→open 变化, 打开那一帧立刻自底向上 ForceRebuildLayoutImmediate(子项 → content);
    ///  2. content 宽/高按视口补齐(锚点拉伸时换算 sizeDelta), 不碰子项自身尺寸;
    ///  3. verticalNormalizedPosition=1 回到顶部;
    ///  4. 连修 4 帧 + 0.2s 后再修一次(TMP/文本换行要两帧才稳);
    ///  5. 每次打开把 tab/content/前 8 个子项的 rect、active、文本、foundCount、FoundCardIds 计数全打日志 ——
    ///     一次真机就能分清是"列表本来就是空"还是"有内容但被裁掉/被压在视口外"。
    /// </summary>
    public class PortIdeasFix : MonoBehaviour
    {
        const string Tag = "[Ideas]";
        const int MaxChildDump = 8;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortIdeasFix]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PortIdeasFix>();
        }

        GameScreen _gs;
        RectTransform _tab;
        ScrollRect _sr;
        RectTransform _parent;
        bool _open;
        float _nextResolve;

        FieldInfo _fiFound;
        FieldInfo _fiElements;
        FieldInfo _fiLabels;

        void Update()
        {
            try
            {
                if (Time.unscaledTime < _nextResolve) return;
                _nextResolve = Time.unscaledTime + 0.5f;
                Resolve();

                if (_tab == null) return;
                bool act = _tab.gameObject.activeInHierarchy && _gs != null;
                if (act && !_open)
                {
                    _open = true;
                    PortLog.Write(Tag + "面板打开 开始修");
                    StartCoroutine(RepairRoutine());
                }
                else if (!act && _open)
                {
                    _open = false;
                    PortLog.Write(Tag + "面板关闭");
                }
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message);
                _nextResolve = Time.unscaledTime + 2f;
            }
        }

        void Resolve()
        {
            if (_gs == null) _gs = UnityEngine.Object.FindObjectOfType<GameScreen>();
            if (_gs == null) return;

            _tab = _gs.IdeasTab;
            _parent = _gs.IdeaElementsParent;
            _sr = _gs.IdeasScrollRect;
            if (_sr == null && _parent != null) _sr = _parent.GetComponentInParent<ScrollRect>();

            if (_fiFound == null)
            {
                var t = typeof(GameScreen);
                _fiFound = t.GetField("foundCount", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                _fiElements = t.GetField("ideaElements", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                _fiLabels = t.GetField("ideaLabels", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            }
        }

        IEnumerator RepairRoutine()
        {
            for (int i = 0; i < 4; i++)
            {
                Repair("第" + i + "帧");
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.2f);
            Repair("0.2s后");
        }

        void Repair(string when)
        {
            if (_gs == null || _parent == null || _sr == null) { Resolve(); if (_sr == null) { PortLog.Write(Tag + when + " 没有 ScrollRect"); return; } }

            // v1.40 日志里 Scroll View 报"子项=0"但 IdeaParent 下有 label —— 说明 ScrollRect.content
            // 可能指向另一个人造空节点。谁真有子项就认谁, 两个都打出来。
            var rd = _sr.content;
            var content = rd;
            if (content == null || (content.childCount == 0 && _parent != null && _parent.childCount > 0)) content = _parent;
            var vp = _sr.viewport;
            if (rd != null && rd != content)
                PortLog.Write(Tag + when + " content 换用 " + content.name + " (ScrollRect.content=" + rd.name + " 子项=" + rd.childCount + ")");

            // 1. 自底向上重建: 每个 label 先重建自己(含其展开的子项), 再重建 content
            for (int i = 0; i < content.childCount; i++)
            {
                var ch = content.GetChild(i) as RectTransform;
                if (ch == null || !ch.gameObject.activeSelf) continue;
                RebuildDeep(ch);
            }
            RebuildDeep(content);

            // 2. 尺寸补齐
            if (vp != null)
            {
                float viewW = vp.rect.width;
                float viewH = vp.rect.height;
                if (viewW > 1f && content.rect.width < viewW - 0.5f)
                    SetAxis(content, 0, viewW, "content宽");

                float pref = LayoutUtility.GetPreferredHeight(content);
                if (pref < 1f) pref = SumChildHeights(content);
                if (pref > content.rect.height + 1f)
                    SetAxis(content, 1, pref, "content高");
            }

            // 3. 回到顶部(只在打开后的前两次修, 免得用户已滚下去时被弹回)
            if (when == "第0帧" || when == "第1帧") _sr.verticalNormalizedPosition = 1f;

            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (vp != null && vp.parent is RectTransform vpp) LayoutRebuilder.ForceRebuildLayoutImmediate(vpp);

            LogState(when, content, vp);
        }

        static void RebuildDeep(RectTransform rt)
        {
            for (int i = 0; i < rt.childCount; i++)
            {
                var ch = rt.GetChild(i) as RectTransform;
                if (ch == null || !ch.gameObject.activeSelf) continue;
                RebuildDeep(ch);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }

        static float SumChildHeights(RectTransform content)
        {
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < content.childCount; i++)
            {
                var ch = content.GetChild(i) as RectTransform;
                if (ch == null || !ch.gameObject.activeSelf) continue;
                float h = ch.rect.height;
                if (h < 1f) h = LayoutUtility.GetPreferredHeight(ch);
                if (h < 1f) h = ch.sizeDelta.y;
                if (h < 1f) continue;
                sum += h;
                n++;
            }
            return n > 0 ? sum : 0f;
        }

        static void SetAxis(RectTransform rt, int axis, float target, string why)
        {
            var parent = rt.parent as RectTransform;
            float pSize = parent != null ? (axis == 0 ? parent.rect.width : parent.rect.height) : 0f;
            float aMin = axis == 0 ? rt.anchorMin.x : rt.anchorMin.y;
            float aMax = axis == 0 ? rt.anchorMax.x : rt.anchorMax.y;
            bool stretched = !Mathf.Approximately(aMin, aMax);

            var sd = rt.sizeDelta;
            float before = axis == 0 ? rt.rect.width : rt.rect.height;
            float v = stretched ? target - pSize : target;
            if (axis == 0) sd.x = v; else sd.y = v;
            rt.sizeDelta = sd;

            PortLog.Write(Tag + why + "修正 " + before.ToString("0") + " → " + target.ToString("0") +
                          (stretched ? " (拉伸锚点, sizeDelta=" + v.ToString("0") + ")" : " (固定锚点)"));
        }

        void LogState(string when, RectTransform content, RectTransform vp)
        {
            int found = -1, elems = -1, labels = -1, elemsActive = -1;
            try
            {
                if (_fiFound != null) found = Convert.ToInt32(_fiFound.GetValue(_gs));
                var el = _fiElements != null ? _fiElements.GetValue(_gs) as IList : null;
                if (el != null)
                {
                    elems = el.Count;
                    elemsActive = 0;
                    for (int i = 0; i < el.Count; i++)
                    {
                        var c = el[i] as Component;
                        if (c != null && c.gameObject.activeSelf) elemsActive++;
                    }
                }
                var lb = _fiLabels != null ? _fiLabels.GetValue(_gs) as IList : null;
                if (lb != null) labels = lb.Count;
            }
            catch { }

            int foundIds = -1;
            try
            {
                var wm = WorldManager.instance;
                if (wm != null && wm.CurrentSave != null) foundIds = wm.CurrentSave.FoundCardIds.Count;
            }
            catch { }

            int childTotal = content.childCount, childActive = 0;
            for (int i = 0; i < childTotal; i++) if (content.GetChild(i).gameObject.activeSelf) childActive++;

            string noIdeas = "?";
            try { noIdeas = _gs.NoIdeasYetText != null ? _gs.NoIdeasYetText.gameObject.activeSelf.ToString() : "NULL"; } catch { }

            PortLog.Write(Tag + when + " tab=" + (vp != null ? vp.rect.width.ToString("0") + "x" + vp.rect.height.ToString("0") : "?") +
                          " content=" + content.rect.width.ToString("0") + "x" + content.rect.height.ToString("0") +
                          " extra=" + (content.rect.height - (vp != null ? vp.rect.height : 0f)).ToString("0") +
                          " 子项=" + childActive + "/" + childTotal +
                          " foundCount=" + found + " ideaElements=" + elemsActive + "/" + elems +
                          " labels=" + labels + " FoundCardIds=" + foundIds +
                          " NoIdeasYet=" + noIdeas);

            int dumped = 0;
            for (int i = 0; i < childTotal && dumped < MaxChildDump; i++)
            {
                var ch = content.GetChild(i) as RectTransform;
                if (ch == null) continue;
                string text = "";
                var tmp = ch.GetComponentInChildren<TMP_Text>(true);
                if (tmp != null && tmp.text != null)
                {
                    text = tmp.text.Replace("\n", " ");
                    if (text.Length > 18) text = text.Substring(0, 18);
                }
                float y = ch.anchoredPosition.y;
                bool inside = ch.rect.height > 1f && y <= content.rect.height - content.anchoredPosition.y + 1f && y >= -1f && ch.gameObject.activeSelf;
                PortLog.Write(Tag + "  子[" + i + "] " + ch.name +
                              " act=" + ch.gameObject.activeSelf +
                              " sz=" + ch.rect.width.ToString("0") + "x" + ch.rect.height.ToString("0") +
                              " y=" + y.ToString("0") +
                              " 在内容内=" + inside +
                              " text=" + text);
                dumped++;
            }
        }
    }
}
