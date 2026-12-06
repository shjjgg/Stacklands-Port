// PortRightStack.cs — 右侧竖排补两个原生件按钮 (v1.79)
//
// 需求(用户):
//  1) 对齐键下面再加一个「速度」键 —— 管普通速度/加速/暂停, 图案照样用原版 Speed0/Speed1/Speed10;
//  2) 原来右上角那个速度键的位置改成「点一下直接进设置」。
//
// 做法: 不改 GameScripts.dll。按钮全部用原版件(纸面 sprite/CustomButton/点击音效/悬停)
//  —— 模板与 PortAlignButton 同一套几何匹配。速度键点击等价于原版 GameSpeedButton 的循环
//  (0 → 1 → 5 → 0, GameScreen.Update 里 gameSpeedButtonClicked 分支);
//  设置键点击 = GameCanvas.instance.SetScreen<OptionsScreen>() (原版设置页入口, 与 AccessibilityScreen 同路径)。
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
        GameObject _setGo;
        Image _speedIcon;
        Sprite _gear;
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

        void Start()
        {
            var tex = Resources.Load<Texture2D>("PortGearIcon");
            if (tex != null) _gear = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            else PortLog.Write(Tag + "缺少 Resources/PortGearIcon.png, 设置键图标退化为纯色块");
        }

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

            // ---- 1) 对齐键下面那个: 速度键 ----
            var speedGo = MakeButton(host, src, srcImg, srcIcon, "PortSpeedButton", new Vector2(-18f, -124f),
                                     new Vector2(110f, 110f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                                     "速度", "点一下依次切换 暂停 → 普通 → 加速。");
            var cbSpeed = speedGo.GetComponent<CustomButton>();
            cbSpeed.Clicked += OnSpeedClicked;
            _speedGo = speedGo;

            // ---- 2) 右上角那颗: 改成设置键(顶替原版 GameSpeedButton 的位置) ----
            GameObject setGo;
            bool replacedOriginal = false;
            // 固定贴在屏幕右上角(锚点 1,1)。不跟原版那颗的父节点走 —— 它的父是顶部那条细计数条,
            // 照抄 anchor 会落到那条小条的右上(老 v1.50 踩过同样的坑)。
            setGo = MakeButton(host, src, srcImg, srcIcon, "PortSettingsButton", new Vector2(-18f, -24f),
                               new Vector2(110f, 110f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                               "设置", "打开原版设置页。");
            var gsb = gc.GameSpeedButton;
            if (gsb != null)
            {
                // 速度循环已经搬到对齐键下面那颗, 原版右上这颗让位给设置
                try { if (gsb.Image != null) gsb.Image.raycastTarget = false; } catch { }
                gsb.gameObject.SetActive(false);
                replacedOriginal = true;
            }
            setGo.GetComponent<CustomButton>().Clicked += OnSettingsClicked;
            _setGo = setGo;

            PortLog.Write(Tag + "已建 速度键+设置键, 设置键顶替原版=" + replacedOriginal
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

            if (name == "PortSettingsButton") iimg.sprite = _gear;
            else { _speedIcon = iimg; }   // 速度键图标每帧按 SpeedUp 换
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

        void OnSettingsClicked()
        {
            try
            {
                GameCanvas.instance.SetScreen<OptionsScreen>();
                PortLog.Write(Tag + "打开 OptionsScreen");
            }
            catch (Exception e) { PortLog.Write(Tag + "打开设置失败 " + e.GetType().Name + " " + e.Message); }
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
            if (_setGo != null && _setGo.activeSelf != want) _setGo.SetActive(want);
        }
    }
}
#endif
