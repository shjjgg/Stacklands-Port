// PortAlignButton.cs — 设置齿轮上方加一个「对齐」键 (v0.72)
//
// 1) 定位右下角设置按钮(RectTransform 几何匹配: 贴右缘、竖直中下、纸块比例);
// 2) 在它正上方同尺寸复制一个按钮, 图标用 Resources/PortAlignIcon.png —— 与齿轮同款手绘粗墨线,
//    内容沿用「四张卡牌排成 2×2 + 十字虚线对齐辅助线」的语义, 不加纸底、不加阴影, 与齿轮一样浮在卡场上;
// 3) 点击 = 把同一父节点下散落的卡牌按网格对齐: 保持在场上的相对次序(先上后下、先左后右),
//    用卡牌自身包围盒的 1.12 倍做格距, 以当前重心为中心重排; 只调位置(TargetPosition), 不动父子关系、不动数据。
// 只影响摆位, 不改任何游戏逻辑与美术。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace StacklandsPort
{
    public class PortAlignButton : MonoBehaviour
    {
        const string Tag = "[PortAlign] ";

        static PortAlignButton _inst;
        Button _btn;
        Sprite _icon;
        bool _built;
        GameObject _canvasGo;      // v1.26: 对齐键所在 HUD 画布, 按"当前是不是在牌桌上"开关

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
            if (tex == null) { PortLog.Write(Tag + "缺少 Resources/PortAlignIcon.png, 跳过"); yield break; }
            _icon = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);

            for (int i = 0; i < 120 && !_built; i++)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                try { _built = TryBuild(); }
                catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
            }
            if (!_built) PortLog.Write(Tag + "未找到设置按钮(几何匹配失败)");
        }

        static Sprite FindPaperSprite()
        {
            try
            {
                var all = Resources.FindObjectsOfTypeAll<Sprite>();
                Sprite best = null;
                foreach (var sp in all)
                {
                    if (sp == null) continue;
                    string n = sp.name.ToLowerInvariant();
                    if (n.Contains("sketchy") || n.Contains("paper") || n.Contains("squiggle") || n.Contains("box"))
                    {
                        // 优先带 9 宫 border 的那张
                        if (sp.border.sqrMagnitude > 0f) return sp;
                        if (best == null) best = sp;
                    }
                }
                return best;
            }
            catch { return null; }
        }

        // v0.80: 键盘 E 也能触发对齐(旧版 Input 在本作里不可用, 走新版 InputSystem)
        float lastKeyLog = -999f;

        void Update()
        {
            try
            {
                GateVisibility();
                // v0.85: v0.84 真机日志里从未出现过 "键盘 E 触发" —— Keyboard.current 很可能为 null(设备无实体键盘/InputSystem 未激活)。
                // 这里双路取键 + 每 30s 打一次状态, 下次日志能直接判断是哪条路失效。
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
                // 正在输入框里打字时不要抢键
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null && es.currentSelectedGameObject != null)
                {
                    var sel = es.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>();
                    if (sel != null && sel.isFocused) return;
                }
                int moved = AlignAll();
                PortLog.Write(Tag + "键盘 E 触发, 重排卡牌=" + moved);
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "键盘 E 失败 " + e.GetType().Name + " " + e.Message);
            }
        }

        // ---------- 建按钮 ----------
        // v1.23 定案: 不再去"找"原版设置齿轮 —— v1.22 真机日志证明这条路是错的:
        //   [Gear] 命中 NotificationElement(Clone) rect=253x119 @(2219,368) 隐藏图形=2
        //   也就是几何匹配抓到了一条通知弹窗, 把它的图形关掉、又盖了张齿轮, 用户看到
        //   "玩着玩着出现一个矩形设置按钮, 齿轮很大, 然后就没了"。而 v1.16 起自建设置键已删,
        //   场景里本来就没有齿轮可找(这也是 v1.18 "未找到设置按钮(几何匹配失败)" 的真因)。
        // 现在: 建一个自己的 HUD 画布(Overlay, sortingOrder 拉高), 固定贴右缘、竖向 45% 处,
        //   150x110 纸块 + 撕纸框 + 内缩图标, 不碰任何原版 UI, 不会闪、不会被别人关掉。
        bool TryBuild()
        {
            var canvasGo = new GameObject("PortAlignCanvas");
            _canvasGo = canvasGo;
            UnityEngine.Object.DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            canvasGo.AddComponent<CanvasScaler>();
            canvasGo.AddComponent<GraphicRaycaster>();

            var go = new GameObject("PortAlignButton");
            go.transform.SetParent(canvasGo.transform, false);
            var nrt = go.AddComponent<RectTransform>();
            nrt.anchorMin = new Vector2(1f, 0.5f);
            nrt.anchorMax = new Vector2(1f, 0.5f);
            nrt.pivot = new Vector2(1f, 0.5f);
            nrt.sizeDelta = new Vector2(150f, 110f);
            nrt.anchoredPosition = new Vector2(-24f, 0f);
            nrt.localScale = Vector3.one;
            nrt.localRotation = Quaternion.identity;

            var bg = go.AddComponent<Image>();
            var paper = FindPaperSprite();
            if (paper != null)
            {
                bg.sprite = paper;
                bg.type = paper.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                bg.pixelsPerUnitMultiplier = 1f;
            }
            bg.color = new Color(254f / 255f, 249f / 255f, 228f / 255f, 1f);
            bg.raycastTarget = true;

            go.AddComponent<RectMask2D>();

            _btn = go.AddComponent<Button>();
            _btn.targetGraphic = bg;
            _btn.transition = Selectable.Transition.None;
            _btn.onClick.AddListener(OnClick);

            var icon = new GameObject("PortAlignIcon");
            icon.transform.SetParent(go.transform, false);
            var irt = icon.AddComponent<RectTransform>();
            irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(10f, 10f);
            irt.offsetMax = new Vector2(-10f, -10f);
            var img = icon.AddComponent<Image>();
            img.sprite = _icon; img.color = Color.white; img.preserveAspect = true; img.raycastTarget = false;

            PortLog.Write(Tag + "已建 对齐键(HUD 固定位): 右缘内缩 24, 屏幕 45% 处 尺寸=150x110 纸sprite="
                          + (paper != null ? paper.name : "纯色"));
            return true;
        }

        // v0.88: 真机上这个按钮被每 ~160ms 触发一次(日志 20:44:43.96~45.01 连着几十条
        // "点击对齐, 重排卡牌=6"), 每次都用"当前重心"重算 → 卡越排越散、格距在 1.45~1.52 之间抖。
        // 点击本身没有重复触发逻辑, 是触摸事件被合成了多次; 这里加 0.8s 冷却 + 固定锚点。
        static float _lastAlign = -999f;

        // v1.26: 可见性门控。之前画布是 DontDestroyOnLoad + sortingOrder 32000, 从主菜单一路挂到
        //   读档界面都在 (用户: "对齐按钮出现的时机不对")。只在真正坐在牌桌上时才显示——
        //   GameCanvas.CurrentScreen 是 GameScreen(牌桌)才开; 主菜单/选项/暂停/读档都是别的 SokScreen。
        void GateVisibility()
        {
            if (_canvasGo == null) return;
            bool want = false;
            try
            {
                var gc = GameCanvas.instance;
                if (gc != null) want = gc.CurrentScreen is GameScreen;
            }
            catch { want = false; }
            if (_canvasGo.activeSelf != want) _canvasGo.SetActive(want);
        }

        // ---------- 点击 ----------
        void OnClick()
        {
            try
            {
                if (Time.unscaledTime - _lastAlign < 0.8f) return;
                _lastAlign = Time.unscaledTime;
                int moved = AlignAll();
                PortLog.Write(Tag + "点击对齐, 重排卡牌=" + moved);
            }
            catch (Exception e)
            {
                string trace = e.StackTrace != null ? e.StackTrace : "";
                int nl = trace.IndexOf('\n');
                PortLog.Write(Tag + "对齐失败 " + e.GetType().Name + " " + e.Message + " @" + (nl > 0 ? trace.Substring(0, nl) : trace));
            }
        }

        static bool IsContainer(Transform p)
        {
            if (p == null) return false;
            if (p.GetComponent<GameCard>() != null) return true;      // 卡叠在卡上, 别拆堆
            if (p.GetComponent<Boosterpack>() != null) return true;
            // v0.80: 不再按 "Stack" 名字判断 —— 单卡也挂在 Stack 下, 那样会把所有卡都过滤掉。
            return false;
        }

        int AlignAll()
        {
            // v0.89: 原版根本没有"重排成网格"这回事。原版是 WorldManager.SnapCardsToGrid():
            //     gridAlpha = 1f;
            //     foreach (var c in AllCards)
            //         if (!c.HasParent && !(c.CardData is Mob)) {
            //             var p = c.transform.position;
            //             p.x = RoundToInt(p.x / GridWidth)  * GridWidth;   // GridWidth  = 0.75
            //             p.z = RoundToInt(p.z / GridHeight) * GridHeight;  // GridHeight = 0.85
            //             c.TargetPosition = p;
            //         }
            // 也就是「每张卡吸附到最近的栅格点」并闪一下栅格线, 卡不换位置、不重排、不居中。
            // 我们之前那套"按屏幕行分组 + 网格居中"是自造的, 所以效果和原版完全不一样。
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
