// PortAlignButton.cs — 牌桌「对齐」键 (v1.44 原版化重做)
//
// v1.44 背景: 用户指出「你的对齐像是重做的不像原版」。v0.72~v1.43 的对齐键是自建 HUD 画布 +
//   自建纸块贴图 + 自绘图标, 尺寸/描边/悬停反馈都是我硬编码的, 和原版 HUD 按钮不是一套东西。
// 现在改成「原生件」:
//   1) 不再自建画布 —— 直接挂进原版 HUD 所在画布, 于是缩放、CanvasScaler、层级、刘海安全区
//      全部沿用原版, 一模一样;
//   2) 贴图/尺寸/锚点/九宫格/颜色直接复制原版 HUD 按钮 (GameSpeedButton → MinimizeButton → ViewButton
//      依次兜底), 不自己画纸面;
//   3) 交互也用原版组件 CustomButton 本体 —— 悬停描边、按下缩放、点击音效(AudioManager.me.Click)、
//      禁用态灰化、TooltipText 全部免费继承原版行为, 不再手写 Button;
//   4) 点击行为仍是原版自己的 WorldManager.SnapCardsToGrid() (最近栅格点吸附, 0.75/0.85,
//      不重排不居中 —— 与 PC 按格吸附键完全一致); 图标沿用 PortAlignIcon.png 的手绘墨线语义。
// 只加一个按钮, 不改任何原版 UI 与游戏逻辑。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace StacklandsPort
{
    public class PortAlignButton : MonoBehaviour
    {
        const string Tag = "[PortAlign] ";

        static PortAlignButton _inst;
        CustomButton _btn;
        Sprite _icon;
        GameObject _go;
        RectTransform _srcRt;
        float _pitch;
        bool _viaWorld;      // 模板按钮在 LayoutGroup 里: 我们挂到外层并按世界坐标跟位
        bool _built;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("PortAlignButton");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _inst = go.AddComponent<PortAlignButton>();
        }

        IEnumerator Start()
        {
            var tex = Resources.Load<Texture2D>("PortAlignIcon");
            if (tex != null) _icon = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            else PortLog.Write(Tag + "缺少 Resources/PortAlignIcon.png, 图标退化为纯色块");

            for (int i = 0; i < 240 && !_built; i++)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                try { _built = TryBuild(); }
                catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
            }
            if (!_built) PortLog.Write(Tag + "未找到原版 HUD 按钮作模板(几何匹配失败)");
        }

        float lastKeyLog = -999f;

        void Update()
        {
            try
            {
                GateVisibility();
                if (_go == null) return;
                Follow();


                bool pressed = false;
                try
                {
                    var kb = UnityEngine.InputSystem.Keyboard.current;
                    if (kb != null && kb.eKey.wasPressedThisFrame) pressed = true;
                    if (kb == null && Time.unscaledTime - lastKeyLog > 30f)
                    {
                        lastKeyLog = Time.unscaledTime;
                        PortLog.Write(Tag + "键盘 E: Keyboard.current=null(InputSystem 无活动键盘)");
                    }
                }
                catch (Exception ke)
                {
                    if (Time.unscaledTime - lastKeyLog > 30f)
                    {
                        lastKeyLog = Time.unscaledTime;
                        PortLog.Write(Tag + "键盘 E: InputSystem 异常 " + ke.GetType().Name);
                    }
                }
                if (!pressed)
                {
                    try { if (Input.GetKeyDown(KeyCode.E)) pressed = true; } catch { }
                }
                if (!pressed) return;

                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null && es.currentSelectedGameObject != null)
                {
                    var sel = es.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>();
                    if (sel != null && sel.isFocused) return;
                }
                int moved = AlignAll();
                PortLog.Write(Tag + "键盘 E 触发, 吸附卡牌=" + moved);
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "键盘 E 失败 " + e.GetType().Name + " " + e.Message);
            }
        }

        // ---------- 建按钮(原生件) ----------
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

            CustomButton src = null;
            if (gc.GameSpeedButton != null) src = gc.GameSpeedButton;
            if (src == null) src = gc.MinimizeButton;
            if (src == null) src = gc.ViewButton;
            if (src == null) return false;

            var srcRt = src.transform as RectTransform;
            if (srcRt == null || srcRt.parent == null) return false;
            var srcImg = src.GetComponent<Image>();
            if (srcImg == null) srcImg = src.GetComponentInChildren<Image>(true);
            if (srcImg == null) return false;

            // 已存在就复用
            if (_go != null) { _go.SetActive(true); return true; }

            bool inLayout = srcRt.parent.GetComponent<LayoutGroup>() != null;
            var host = inLayout ? srcRt.parent.parent : srcRt.parent;
            var go = new GameObject("PortAlignButton");
            go.transform.SetParent(host != null ? host : srcRt.parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = srcRt.anchorMin;
            rt.anchorMax = srcRt.anchorMax;
            rt.pivot = srcRt.pivot;
            rt.sizeDelta = srcRt.sizeDelta;
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;

            // 位置: 与模板按钮同基准, 沿"同一排/同一列"的间距挪一格
            float pitch = 0f;
            foreach (Transform sib in srcRt.parent)
            {
                if (sib == srcRt) continue;
                var sibRt = sib as RectTransform;
                if (sibRt == null) continue;
                if (sib.GetComponent<CustomButton>() == null) continue;
                float dx = sibRt.anchoredPosition.x - srcRt.anchoredPosition.x;
                if (Mathf.Abs(dx) > 1f) { pitch = Mathf.Abs(dx); break; }
            }
            if (pitch <= 1f) pitch = srcRt.rect.width + 8f;
            var pos = srcRt.anchoredPosition;
            // 贴右缘的按钮(锚点 x=1)朝屏幕内侧挪一格; 贴左缘的朝内侧挪也同理, 用锚点方向决定符号
            float signInward = (srcRt.anchorMin.x >= 0.5f) ? -1f : 1f;
            pos.x = srcRt.anchoredPosition.x + signInward * pitch;
            pos.y = srcRt.anchoredPosition.y;
            rt.anchoredPosition = pos;

            var img = go.AddComponent<Image>();
            img.sprite = srcImg.sprite;
            img.type = srcImg.type;
            img.pixelsPerUnitMultiplier = srcImg.pixelsPerUnitMultiplier;
            img.color = srcImg.color;
            img.raycastTarget = true;
            img.preserveAspect = false;
            if (img.sprite == null) img.color = new Color(254f / 255f, 249f / 255f, 228f / 255f, 1f);

            // 原版交互组件: 悬停描边/按下缩放/点击音效/Tooltip 全继承
            var cb = go.AddComponent<CustomButton>();
            cb.Image = img;
            cb.ButtonEnabled = true;
            cb.TooltipText = "对齐";
            cb.Clicked += OnClicked;

            // 悬停/点按信息框: 用原版 ShowInfoBox, 文案与原版一致口径
            var si = go.AddComponent<ShowInfoBox>();
            si.InfoBoxTitle = "对齐";
            si.InfoBoxText = "把散落的卡牌吸附到最近的格子。";

            // 图标: 复用模板按钮图标子节点的内缩比例, 换成本作手绘墨线对齐图标
            var srcIcon = FindIconChild(srcRt, srcImg);
            var iconGo = new GameObject("PortAlignIcon");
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
            iimg.sprite = _icon;
            iimg.color = Color.white;
            iimg.preserveAspect = true;
            iimg.raycastTarget = false;

            _go = go;
            _btn = cb;
            _srcRt = srcRt;
            _pitch = pitch;
            _viaWorld = inLayout;
            PortLog.Write(Tag + "已建 原生对齐键: 模板=" + src.name
                + " sprite=" + (srcImg.sprite != null ? srcImg.sprite.name : "无")
                + " size=" + rt.sizeDelta.x.ToString("F0") + "x" + rt.sizeDelta.y.ToString("F0")
                + " pos=" + rt.anchoredPosition.x.ToString("F0") + "," + rt.anchoredPosition.y.ToString("F0")
                + " 图标=" + (srcIcon != null ? "继承模板内缩" : "默认内缩"));
            return true;
        }

        // 模板按钮若被 LayoutGroup 管着, 我们挂在外层并按世界坐标跟位, 保证始终贴在它左侧一格
        void Follow()
        {
            if (!_viaWorld || _srcRt == null || _go == null) return;
            var rt = _go.transform as RectTransform;
            if (rt == null) return;
            var cv = _srcRt.GetComponentInParent<Canvas>();
            float sf = cv != null ? cv.scaleFactor : 1f;
            rt.position = _srcRt.position - new Vector3(_pitch * sf, 0f, 0f);
        }

        void OnClicked()
        {
            try
            {
                if (Time.unscaledTime - _lastAlign < 0.8f) return;
                _lastAlign = Time.unscaledTime;
                int moved = AlignAll();
                PortLog.Write(Tag + "点击对齐(原生键), 吸附卡牌=" + moved);
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "对齐失败 " + e.GetType().Name + " " + e.Message);
            }
        }

        static float _lastAlign = -999f;

        // 只在真正坐在牌桌上时才显示(与 v1.26 同一口径)
        void GateVisibility()
        {
            if (_go == null) return;
            bool want = false;
            try
            {
                var gcv = GameCanvas.instance;
                if (gcv != null) want = gcv.CurrentScreen is GameScreen;
            }
            catch { want = false; }
            if (_go.activeSelf != want) _go.SetActive(want);
        }

        // 原版口径: WorldManager.SnapCardsToGrid() —— 每张卡吸附到最近的栅格点并闪一下栅格线,
        // 卡不换位置、不重排、不居中(0.75 / 0.85 格距, PC 同款)。
        int AlignAll()
        {
            var wm = WorldManager.instance;
            if (wm == null) return 0;
            int n = 0;
            try
            {
                foreach (var c in wm.AllCards)
                {
                    if (c == null || c.HasParent || c.CardData is Mob) continue;
                    n++;
                }
            }
            catch { }
            wm.SnapCardsToGrid();
            return n;
        }
    }
}
