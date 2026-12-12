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
        // 选模板: 整屏 CustomButton 里挑"最像图标按钮"的那个 —— 接近正方形、边长 40~140、有 sprite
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
                    if (cb.GetComponentInChildren<CustomButton>(true) != cb) continue;  // 不要容器型
                    // 越接近 90×90 越优先; 在 GameScreen 下的再加分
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

            // v1.51: 模板不再是"指定的那个" —— 真机日志证明 GameSpeedButton 指向的是 TimeBackground
            //   (370x60 的长条计时背景), 照抄尺寸就成了长扁条。改成整屏扫 CustomButton, 按"接近正方形、
            //   边长 40~140、有 sprite"打分选模板, 并把尺寸取 rect.size(实际布局尺寸)而非 sizeDelta。
            CustomButton src = PickTemplate(gc);
            if (src == null) return false;

            var srcRt = src.transform as RectTransform;
            if (srcRt == null || srcRt.parent == null) return false;
            var srcImg = src.GetComponent<Image>();
            if (srcImg == null) srcImg = src.GetComponentInChildren<Image>(true);
            if (srcImg == null) return false;

            // 已存在就复用
            if (_go != null) { _go.SetActive(true); return true; }

            // v1.50: 真机(v1.49)截图证明还贴在右上角 —— 根因不是锚点值, 是**父节点选错**:
            //   模板按钮(GameSpeedButton)的 parent 是那条"0/2 1 4/20"计数条(RectTransform 只有一小条),
            //   anchor(1,0.5) 是相对这条小条解析的 ⇒ 落到小条的右中 = 屏幕右上。
            //   现在挂到 Canvas 根(RectTransform 铺满屏幕)上, anchor(1,0.5) 才是"屏幕右缘、竖直居中"。
            Canvas hudCanvas = null;
            try
            {
                var c0 = src.GetComponentInParent<Canvas>();
                if (c0 != null) hudCanvas = c0.rootCanvas != null ? c0.rootCanvas : c0;
            }
            catch { hudCanvas = null; }
            if (hudCanvas == null)
            {
                try
                {
                    Canvas best = null;
                    foreach (var c in UnityEngine.Object.FindObjectsOfType<Canvas>())
                    {
                        if (c == null || !c.isActiveAndEnabled) continue;
                        if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                        var crt = c.transform as RectTransform;
                        if (crt == null || crt.rect.width < Screen.width * 0.9f) continue;
                        if (best == null || crt.rect.width > ((RectTransform)best.transform).rect.width) best = c;
                    }
                    hudCanvas = best;
                }
                catch { hudCanvas = null; }
            }
            var host = hudCanvas != null ? hudCanvas.transform : srcRt.parent;
            var hostRt = host as RectTransform;
            PortLog.Write(Tag + "宿主 canvas=" + (hudCanvas != null ? hudCanvas.name : "null")
                + " rect=" + (hostRt != null ? hostRt.rect.width.ToString("F0") + "x" + hostRt.rect.height.ToString("F0") : "?")
                + " screen=" + Screen.width + "x" + Screen.height
                + " 模板父=" + srcRt.parent.name);
            var go = new GameObject("PortAlignButton");
            go.transform.SetParent(host, false);
            var rt = go.AddComponent<RectTransform>();
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            // v1.52: 模板只提供"纸面贴图与九宫格", 尺寸自己定 —— 模板是 40x40 的折叠键, 照抄太小。
            var srcSize = new Vector2(110f, 110f);
            rt.sizeDelta = srcSize;
            rt.anchoredPosition = new Vector2(-18f, 0f);

            // 若模板在 LayoutGroup 里, 给个 ignoreLayout, 免得布局把我们挪走/被我们挤动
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
            this.host = host;
            _srcRt = srcRt;
            PortLog.Write(Tag + "已建 原生对齐键: 模板=" + src.name
                + " sprite=" + (srcImg.sprite != null ? srcImg.sprite.name : "无")
                + " size=" + rt.sizeDelta.x.ToString("F0") + "x" + rt.sizeDelta.y.ToString("F0")
                + " pos=" + rt.anchoredPosition.x.ToString("F0") + "," + rt.anchoredPosition.y.ToString("F0")
                + " 图标=" + (srcIcon != null ? "继承模板内缩" : "默认内缩"));
            return true;
        }

        // v1.48: 落点自检 —— 每 2s 打一次按钮的屏幕矩形, 日志里能直接核对它到底在哪
        void Follow()
        {
            if (_go == null) return;
            if (Time.unscaledTime - _lastPosLog < 2f) return;
            _lastPosLog = Time.unscaledTime;
            var rt = _go.transform as RectTransform;
            if (rt == null) return;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var cv2 = host != null ? host.GetComponent<Canvas>() : null;
            var crt = host as RectTransform;
            if (crt != null)
                PortLog.Write(Tag + "画布 host=" + host.name + " rect=" + crt.rect.width.ToString("F0")
                    + "x" + crt.rect.height.ToString("F0") + " overlay=" + (cv2 != null && cv2.renderMode == RenderMode.ScreenSpaceOverlay));
            PortLog.Write(Tag + "落点 屏幕=" + Screen.width + "x" + Screen.height
                + " 按钮世界=" + corners[0].ToString("F0") + "~" + corners[2].ToString("F0")
                + " active=" + _go.activeSelf + " anchor=" + rt.anchorMin + " pos=" + rt.anchoredPosition.ToString("F0"));
        }

        float _lastPosLog = -999f;
        Transform host;

        void OnClicked()
        {
            try
            {
                if (Time.unscaledTime - _lastAlign < 0.8f) return;
                _lastAlign = Time.unscaledTime;
                int moved = AlignAll();
                PortLog.Write(Tag + "点击对齐(原生键), 吸附卡牌=" + moved);
                ShowHint("对齐", "把散落的卡牌吸附到最近的格子。", 5f);
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "对齐失败 " + e.GetType().Name + " " + e.Message);
            }
        }

        static float _lastAlign = -999f;

        // v1.54: 触屏没有 hover, 原版 ShowInfoBox 只在 KeyboardMouse/Controller 生效,
        //   所以点完对齐后主动把左下角信息框(InfoBox)写上功能说明, 停留 5 秒再清掉。
        Coroutine _hintCo;
        void ShowHint(string title, string text, float sec)
        {
            var gs = GameScreen.instance;
            if (gs == null || gs.InfoTitle == null || gs.InfoText == null) return;
            gs.InfoTitle.text = title;
            gs.InfoText.text = text;
            if (_hintCo != null) StopCoroutine(_hintCo);
            _hintCo = StartCoroutine(HintHold(gs, title, sec));
        }

        System.Collections.IEnumerator HintHold(GameScreen gs, string title, float sec)
        {
            float t = 0f;
            while (t < sec)
            {
                t += Time.unscaledDeltaTime;
                // 被别的逻辑改写就提前收手, 免得跟游戏自己刷新打架
                if (gs != null && gs.InfoTitle != null && gs.InfoTitle.text != title) break;
                yield return null;
            }
            if (gs != null && gs.InfoTitle != null && gs.InfoTitle.text == title)
            {
                gs.InfoTitle.text = "";
                gs.InfoText.text = "";
            }
            _hintCo = null;
        }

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

        // 对齐 = 原版"就近吸格" + 一格只放一摞。
        //   原版 WorldManager.SnapCardsToGrid() 只做 x=round(x/0.75)*0.75、z=round(z/0.85)*0.85:
        //   它保证"吸到最近的格心", 但不保证两个格心不撞车 —— 间距不足半格的两张卡会吸进同一格
        //   完全重叠, 随后原版 PushAwayFromOthers 又会互相顶开, 于是点完看着位置是乱的。
        //   v1.87 起保留"就近"规则本身(不排序、不重排、不居中), 只补一条占格约束:
        //   同一格已有卡就沿格线向外找最近的空格, 落点始终在格心上 —— 位置可预期、不叠不顶。
        static long CellKey(int kx, int kz) { return ((long)kx << 32) ^ (uint)kz; }

        int AlignAll()
        {
            var wm = WorldManager.instance;
            if (wm == null) return 0;
            float cw = Mathf.Max(0.1f, wm.GridWidth);
            float ch = Mathf.Max(0.1f, wm.GridHeight);

            var list = new List<GameCard>();
            foreach (var c in wm.AllCards)
            {
                if (c == null || c.CardData == null) continue;
                if (c.HasParent || c.BeingDragged) continue;              // 摞里的跟随根卡; 手上按着的不抢
                if (c.CardData is Mob) continue;                          // 村民自己走
                if (c.IsWorking || c.IsEquipped) continue;                // 干活/装备中不挪
                if (c.MyBoard == null || !c.MyBoard.IsCurrent) continue;  // 只管当前牌桌
                list.Add(c);
            }
            int n = list.Count;
            if (n == 0) { wm.SnapCardsToGrid(); return 0; }

            // 先占格顺序: 本来离格心越近的先占(它才是"该留在这一格"的), 再按位置保证可复现
            list.Sort(delegate (GameCard a, GameCard b)
            {
                var pa = a.transform.position;
                var pb = b.transform.position;
                float oa = Mathf.Abs(pa.x - Mathf.Round(pa.x / cw) * cw) + Mathf.Abs(pa.z - Mathf.Round(pa.z / ch) * ch);
                float ob = Mathf.Abs(pb.x - Mathf.Round(pb.x / cw) * cw) + Mathf.Abs(pb.z - Mathf.Round(pb.z / ch) * ch);
                if (Mathf.Abs(oa - ob) > 1e-4f) return oa.CompareTo(ob);
                if (Mathf.Abs(pb.z - pa.z) > 0.01f) return pb.z.CompareTo(pa.z);
                return pa.x.CompareTo(pb.x);
            });

            float halfW = Mathf.Max(0.1f, list[0].GetWidth()) * 0.5f;
            float halfH = Mathf.Max(0.1f, list[0].GetHeight()) * 0.5f;
            var lim = wm.CurrentBoard != null ? wm.CurrentBoard.WorldBounds
                                              : new Bounds(Vector3.zero, new Vector3(200f, 1f, 200f));

            var taken = new Dictionary<long, int>(n * 2);
            int pushed = 0, moved = 0;
            for (int i = 0; i < n; i++)
            {
                var c = list[i];
                var p = c.transform.position;
                int kx = Mathf.RoundToInt(p.x / cw);
                int kz = Mathf.RoundToInt(p.z / ch);
                if (taken.ContainsKey(CellKey(kx, kz)))
                {
                    // 沿格线向外找最近的空格(按到本卡当前位置的真实距离挑)
                    pushed++;
                    float bestD = float.MaxValue;
                    int bx = kx, bz = kz;
                    for (int r = 1; r <= 40 && bestD == float.MaxValue; r++)
                    {
                        for (int dx = -r; dx <= r; dx++)
                        {
                            for (int dz = -r; dz <= r; dz++)
                            {
                                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue;   // 只看第 r 圈
                                int tx = kx + dx, tz = kz + dz;
                                if (taken.ContainsKey(CellKey(tx, tz))) continue;
                                float ex = tx * cw, ez = tz * ch;
                                if (ex < lim.min.x + halfW + 0.1f || ex > lim.max.x - halfW - 0.1f) continue;
                                if (ez < lim.min.z + halfH + 0.1f || ez > lim.max.z - halfH - 0.1f) continue;
                                float d = (ex - p.x) * (ex - p.x) + (ez - p.z) * (ez - p.z);
                                if (d < bestD) { bestD = d; bx = tx; bz = tz; }
                            }
                        }
                    }
                    if (bestD == float.MaxValue) { bx = kx; bz = kz; }   // 40 圈内没空位就原地(极端拥挤)
                    kx = bx; kz = bz;
                }
                taken[CellKey(kx, kz)] = 1;

                float x = Mathf.Clamp(kx * cw, lim.min.x + halfW + 0.1f, lim.max.x - halfW - 0.1f);
                float z = Mathf.Clamp(kz * ch, lim.min.z + halfH + 0.1f, lim.max.z - halfH - 0.1f);
                var t = c.transform.position;
                t.x = x;
                t.z = z;
                c.TargetPosition = t;
                moved++;
            }
            wm.gridAlpha = 1f;   // 原版的格线闪一下
            if (_inst != null) _inst.StartCoroutine(_inst.HoldGrid(wm, 2.5f));   // v1.89: 亮度保持 2.5s, 方便肉眼核对格线是否与卡片严格对格

            PortLog.Write(Tag + "对齐 n=" + n + " 挪=" + moved + " 撞格改派=" + pushed
                + " 格=" + cw.ToString("F2") + "/" + ch.ToString("F2"));
            return moved;
        }

        // v1.90 诊断用: 让格线以"低亮度"多亮 2.5 秒。原版 WorldManager 一帧就把 gridAlpha 拉到接近 0,
        // 手机上只能看到一下。这里把亮度压在 0.15 撑 2.5 秒 —— 峰值不再满亮(1.0), 观感接近原版衰减后的状态,
        // 但足够看清格线和卡片是否严格对格。只改亮度, 不改任何绘制内容与位置。
        IEnumerator HoldGrid(WorldManager wm, float seconds)
        {
            float t = 0f;
            while (t < seconds && wm != null)
            {
                wm.gridAlpha = 0.15f;
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }
    }
}
