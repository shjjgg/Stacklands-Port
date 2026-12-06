// PortRightStack.cs — 右侧补一颗速度快捷键 + 时间格子可点 (v1.81)
//
// 需求(用户, 最终口径):
//  1) 废弃齿轮(设置)按钮 —— 不碰原版 UI;
//  2) 原版右上角的▶速度键、时间格子、计数条一律原样保留;
//  3) 只额外加两颗: 对齐键(见 PortAlignButton) + 它下面的「速度」快捷键(暂停/普通/加速, 原版图标);
//  4) 点右上角「显示时间的格子」= 进暂停菜单(PauseScreen), 等同原版 TogglePause 的路子。
//
// 做法: 不改 GameScripts.dll, 也不改原版布局。速度键点击等价于原版 GameScreen.Update 的循环
//  (0 → 1 → 5 → 0); 时间格子用一层透明遮罩接点击, 遮罩右边界避开原版▶, 不给原版按钮挡路。
#if UNITY_EDITOR || UNITY_ANDROID
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace StacklandsPort
{
    public class PortRightStack : MonoBehaviour
    {
        const string Tag = "[PortRightStack] ";

        static PortRightStack _inst;
        GameObject _speedGo;
        GameObject _timeTap;
        Image _speedIcon;
        int _iconSpeed = -1;
        bool _built;
        float _nextTry;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("PortRightStack");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _inst = go.AddComponent<PortRightStack>();
        }

        void Start() { }

        void Update()
        {
            Gate();
            if (!_built)
            {
                if (Time.realtimeSinceStartup < _nextTry) return;
                _nextTry = Time.realtimeSinceStartup + 0.5f;
                try { _built = TryBuild(); }
                catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
                return;
            }
            RefreshSpeedIcon();
            if (_timeTap == null)
            {   // 首帧 TimeRect 还没就绪时补挂(只补遮罩, 不再重建按钮)
                try { TryAttachTimeCellTap(GameCanvas.instance.CurrentScreen as GameScreen); } catch { }
            }
        }

        // 模板: 整屏 CustomButton 里挑最像图标键的(与 PortAlignButton 同一口径)
        static CustomButton PickTemplate(GameScreen gc)
        {
            CustomButton best = null;
            float bestScore = float.MinValue;
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<CustomButton>(true);
                foreach (var cb in all)
                {
                    if (cb == null || !cb.isActiveAndEnabled) continue;
                    var rt = cb.transform as RectTransform;
                    if (rt == null) continue;
                    var sz = rt.rect.size;
                    if (sz.x < 40f || sz.x > 140f || sz.y < 40f || sz.y > 140f) continue;
                    float aspect = sz.x / Mathf.Max(1f, sz.y);
                    if (aspect < 0.7f || aspect > 1.4f) continue;
                    var im = cb.GetComponent<Image>();
                    if (im == null || im.sprite == null) continue;
                    if (cb.GetComponentInChildren<CustomButton>(true) != cb) continue;
                    float near = 1f - Mathf.Min(1f, Mathf.Abs(sz.x - 90f) / 90f);
                    bool onScreen = true;
                    try { onScreen = gc != null && cb.transform.IsChildOf(gc.transform); } catch { }
                    float score = near + (onScreen ? 0.5f : 0f) + (im.sprite.border.sqrMagnitude > 0f ? 0.1f : 0f);
                    if (score > bestScore) { bestScore = score; best = cb; }
                }
            }
            catch { }
            return best;
        }

        static Image FindIconChild(Transform srcRoot, Image srcRootImg)
        {
            var imgs = srcRoot.GetComponentsInChildren<Image>(true);
            foreach (var im in imgs)
            {
                if (im == srcRootImg) continue;
                if (im.gameObject == srcRoot.gameObject) continue;
                return im;
            }
            return null;
        }

        bool TryBuild()
        {
            GameScreen gc = null;
            try
            {
                var cv = GameCanvas.instance;
                if (cv != null) gc = cv.CurrentScreen as GameScreen;
            }
            catch { }
            if (gc == null) return false;

            var src = PickTemplate(gc);
            if (src == null) return false;
            var srcRt = src.transform as RectTransform;
            if (srcRt == null || srcRt.parent == null) return false;
            var srcImg = src.GetComponent<Image>();
            if (srcImg == null) srcImg = src.GetComponentInChildren<Image>(true);
            if (srcImg == null) return false;

            Canvas hudCanvas = null;
            try
            {
                var c0 = src.GetComponentInParent<Canvas>();
                if (c0 != null) hudCanvas = c0.rootCanvas != null ? c0.rootCanvas : c0;
            }
            catch { hudCanvas = null; }
            var host = hudCanvas != null ? hudCanvas.transform : srcRt.parent;
            var srcIcon = FindIconChild(srcRt, srcImg);

            // ---- 1) 对齐键下面那颗: 速度快捷键(原版图标, 0/1/5 循环) ----
            var speedGo = MakeButton(host, src, srcImg, srcIcon, "PortSpeedButton", new Vector2(-18f, -124f),
                                     new Vector2(110f, 110f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                                     "速度", "点一下依次切换 暂停 → 普通 → 加速。");
            speedGo.GetComponent<CustomButton>().Clicked += OnSpeedClicked;
            _speedGo = speedGo;

            // ---- 2) 原版 UI 一律保持原样: ▶ 速度键/时间格子/计数条都不动, 只给时间格子加点击层 ----
            TryAttachTimeCellTap(gc);

            PortLog.Write(Tag + "已建 速度快捷键; 时间格子可点=" + (_timeTap != null)
                + " 模板=" + src.name + " host=" + host.name);
            return true;
        }

        GameObject MakeButton(Transform host, CustomButton src, Image srcImg, Image srcIcon, string name,
                              Vector2 pos, Vector2 size, Vector2 anchorMin, Vector2 anchorMax,
                              string title, string tip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(host, false);
            var rt = go.AddComponent<RectTransform>();
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = anchorMax;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;

            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            var img = go.AddComponent<Image>();
            img.sprite = srcImg.sprite;
            img.type = srcImg.type;
            img.pixelsPerUnitMultiplier = srcImg.pixelsPerUnitMultiplier;
            img.color = srcImg.color;
            img.raycastTarget = true;
            img.preserveAspect = false;
            if (img.sprite == null) img.color = new Color(254f / 255f, 249f / 255f, 228f / 255f, 1f);

            var cb = go.AddComponent<CustomButton>();
            cb.Image = img;
            cb.ButtonEnabled = true;
            cb.TooltipText = title;
            var si = go.AddComponent<ShowInfoBox>();
            si.InfoBoxTitle = title;
            si.InfoBoxText = tip;

            var iconGo = new GameObject(name + "Icon");
            iconGo.transform.SetParent(go.transform, false);
            var irt = iconGo.AddComponent<RectTransform>();
            if (srcIcon != null)
            {
                var sirt = srcIcon.transform as RectTransform;
                irt.anchorMin = sirt.anchorMin;
                irt.anchorMax = sirt.anchorMax;
                irt.offsetMin = sirt.offsetMin;
                irt.offsetMax = sirt.offsetMax;
                irt.pivot = sirt.pivot;
            }
            else
            {
                irt.anchorMin = Vector2.zero;
                irt.anchorMax = Vector2.one;
                irt.offsetMin = new Vector2(10f, 10f);
                irt.offsetMax = new Vector2(-10f, -10f);
            }
            var iimg = iconGo.AddComponent<Image>();
            iimg.sprite = null;
            iimg.color = Color.white;
            iimg.preserveAspect = true;
            iimg.raycastTarget = false;

            _speedIcon = iimg;   // 速度键图标每帧按 SpeedUp 换
            return go;
        }

        void RefreshSpeedIcon()
        {
            if (_speedIcon == null) return;
            var wm = WorldManager.instance;
            if (wm == null) return;
            int sp = wm.SpeedUp >= 5f ? 10 : (wm.SpeedUp >= 1f ? 1 : 0);
            if (sp == _iconSpeed) return;
            var sm = SpriteManager.instance;
            if (sm == null) return;
            var s = sp == 10 ? sm.Speed10 : (sp == 1 ? sm.Speed1 : sm.Speed0);
            if (s != null) { _speedIcon.sprite = s; _iconSpeed = sp; }
        }

        void OnSpeedClicked()
        {
            try
            {
                var wm = WorldManager.instance;
                if (wm == null) return;
                // 原版 GameScreen.Update: 0 → 1 → 5 → 0
                if (wm.SpeedUp == 0f) wm.SpeedUp = 1f;
                else if (wm.SpeedUp == 1f) wm.SpeedUp = 5f;
                else wm.SpeedUp = 0f;
                PortLog.Write(Tag + "速度 -> " + wm.SpeedUp);
                RefreshSpeedIcon();
            }
            catch (Exception e) { PortLog.Write(Tag + "速度切换失败 " + e.GetType().Name + " " + e.Message); }
        }

        // 时间格子(TimeRect)点一下 = 原版暂停路子: TogglePause 会把 CurrentGameState 置 Paused 并 SetScreen<PauseScreen>()
        void OnTimeCellClicked()
        {
            try
            {
                var wm = WorldManager.instance;
                if (wm == null) return;
                if (!(GameCanvas.instance.CurrentScreen is GameScreen)) return;
                wm.TogglePause();
                PortLog.Write(Tag + "时间格子 -> 暂停菜单 state=" + wm.CurrentGameState);
            }
            catch (Exception e) { PortLog.Write(Tag + "打开暂停菜单失败 " + e.GetType().Name + " " + e.Message); }
        }

        void TryAttachTimeCellTap(GameScreen gc)
        {
            var timeRt = gc != null ? gc.TimeRect : null;
            if (timeRt == null) { PortLog.Write(Tag + "GameScreen.TimeRect 为空, 时间格子不可点"); return; }
            if (_timeTap != null && _timeTap.transform.parent == timeRt) return;

            var go = new GameObject("PortTimeCellTap");
            go.transform.SetParent(timeRt, false);
            var rt = go.AddComponent<RectTransform>();
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            // 遮罩别盖住原版▶(GameSpeedButton): 右边界退到它左边, 让原版那颗照旧能点
            try
            {
                var sb = gc.GameSpeedButton;
                if (sb != null && sb.transform is RectTransform srt && srt.IsChildOf(timeRt))
                {
                    // 用世界坐标量▶左边缘到时间格右边界的距离, 避免踩 anchor/pivot 各异的坑
                    var cw = new Vector3[4];
                    var cs = new Vector3[4];
                    timeRt.GetWorldCorners(cw);
                    srt.GetWorldCorners(cs);
                    float tRight = cw[2].x;
                    float sLeft = Mathf.Min(cs[0].x, cs[3].x);
                    float gapWorld = Mathf.Max(0f, tRight - sLeft);
                    float sx = Mathf.Abs(timeRt.lossyScale.x) < 0.0001f ? 1f : Mathf.Abs(timeRt.lossyScale.x);
                    float gapLocal = gapWorld / sx + 4f;      // 再留 4px 余量
                    if (gapLocal < timeRt.rect.width) rt.offsetMax = new Vector2(-gapLocal, 0f);
                    else PortLog.Write(Tag + "▶占满整格, 遮罩退化为整格可点(原版▶点击将被我们接管)");
                }
            }
            catch { }

            var img = go.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);   // 完全透明, 只当点击热区
            img.raycastTarget = true;

            var tap = go.AddComponent<PortTapTarget>();
            tap.OnTap = OnTimeCellClicked;
            _timeTap = go;
            PortLog.Write(Tag + "时间格子遮罩已建 size=" + rt.rect.size);
        }

        void Gate()
        {
            bool want = false;
            try
            {
                var gcv = GameCanvas.instance;
                if (gcv != null) want = gcv.CurrentScreen is GameScreen;
            }
            catch { want = false; }
            if (_speedGo != null && _speedGo.activeSelf != want) _speedGo.SetActive(want);
            if (_timeTap != null && _timeTap.activeSelf != want) _timeTap.SetActive(want);
        }
    }
}
#endif
