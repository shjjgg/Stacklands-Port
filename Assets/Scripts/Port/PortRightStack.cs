// PortRightStack.cs — 右侧补一颗速度快捷键 (v1.82)
//
// 需求(用户, 最终口径):
//  1) 废弃齿轮(设置)按钮 —— 不碰原版 UI;
//  2) 原版右上角的▶速度键、时间格子、计数条一律原样保留;
//  3) 只额外加两颗: 对齐键(见 PortAlignButton) + 它下面的「速度」快捷键(暂停/普通/加速, 原版图标);
//  4) 点右上角「显示时间的格子」= 进暂停菜单(PauseScreen) —— 由 PortPauseHold 轻点接管(本文件不掺和)。
//
// 做法: 不改 GameScripts.dll, 也不改原版布局。速度键点击等价于原版 GameScreen.Update 的循环
//  (0 → 1 → 5 → 0)。
#if UNITY_EDITOR || UNITY_ANDROID || UNITY_WEBGL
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
        Image _speedIcon;
        int _iconSpeed = -1;
        bool _built;
        float _nextTry;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            if (!PortMobileGate.Active) return;   // v1.92: 桌面 WebGL 走原版 PC 界面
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

            // ---- 2) 原版 UI 一律保持原样(▶/时间格/计数条都由 PortPauseHold 处理轻点) ----
            PortLog.Write(Tag + "已建 速度快捷键 模板=" + src.name + " host=" + host.name);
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
        }
    }
}
#endif
