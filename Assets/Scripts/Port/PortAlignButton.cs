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
        RectTransform _gear;
        Button _btn;
        Sprite _icon;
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

        // v0.80: 键盘 E 也能触发对齐(旧版 Input 在本作里不可用, 走新版 InputSystem)
        float lastKeyLog = -999f;

        void Update()
        {
            try
            {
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
        bool TryBuild()
        {
            var btns = FindObjectsOfType<Button>(true);
            float W = Screen.width, H = Screen.height;
            Button best = null; float bestD = float.MaxValue;
            foreach (var b in btns)
            {
                var rt = b.transform as RectTransform;
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                var p0 = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                var p2 = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                var c = RectTransformUtility.WorldToScreenPoint(null, rt.position);
                float w = Mathf.Abs(p2.x - p0.x), h = Mathf.Abs(p2.y - p0.y);
                if (w < 60 || w > 400 || h < 40 || h > 300) continue;
                float aspect = w / Mathf.Max(h, 1f);
                if (aspect < 0.9f || aspect > 2.4f) continue;
                if (c.x < W * 0.88f) continue;
                if (c.y < H * 0.22f || c.y > H * 0.60f) continue;
                // 排除自己建的按钮
                if (b.gameObject.name == "PortAlignButton") continue;
                float d = Mathf.Abs(W - c.x) + Mathf.Abs(c.y - H * 0.40f);
                if (d < bestD) { bestD = d; best = b; }
            }
            if (best == null) return false;

            _gear = best.transform as RectTransform;
            var parent = _gear.parent as RectTransform;
            if (parent == null) parent = _gear;

            var go = new GameObject("PortAlignButton");
            go.transform.SetParent(parent, false);
            var nrt = go.AddComponent<RectTransform>();
            nrt.anchorMin = _gear.anchorMin; nrt.anchorMax = _gear.anchorMax;
            nrt.pivot = _gear.pivot;
            nrt.sizeDelta = _gear.sizeDelta;
            nrt.anchoredPosition = _gear.anchoredPosition + new Vector2(0f, _gear.rect.height * 1.5f);
            nrt.localScale = Vector3.one;
            nrt.localRotation = Quaternion.identity;

            var bg = go.AddComponent<Image>();
            bg.color = new Color(1f, 1f, 1f, 0f);   // 透明底, 但保留 raycast
            bg.raycastTarget = true;

            _btn = go.AddComponent<Button>();
            _btn.targetGraphic = bg;
            _btn.transition = Selectable.Transition.None;
            _btn.onClick.AddListener(OnClick);

            var icon = new GameObject("PortAlignIcon");
            icon.transform.SetParent(go.transform, false);
            var irt = icon.AddComponent<RectTransform>();
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.pivot = new Vector2(0.5f, 0.5f);
            float side = Mathf.Min(Mathf.Abs(_gear.rect.width), Mathf.Abs(_gear.rect.height)) * 0.72f;
            irt.sizeDelta = new Vector2(side, side);
            irt.anchoredPosition = Vector2.zero;
            var img = icon.AddComponent<Image>();
            img.sprite = _icon; img.color = Color.white; img.preserveAspect = true; img.raycastTarget = false;

            PortLog.Write(Tag + "已建 对齐键 于 " + _gear.name + " 上方 side=" + Mathf.RoundToInt(side)
                + " 齿轮锚点=" + _gear.anchoredPosition + " 对齐键锚点=" + nrt.anchoredPosition);
            return true;
        }

        // v0.88: 真机上这个按钮被每 ~160ms 触发一次(日志 20:44:43.96~45.01 连着几十条
        // "点击对齐, 重排卡牌=6"), 每次都用"当前重心"重算 → 卡越排越散、格距在 1.45~1.52 之间抖。
        // 点击本身没有重复触发逻辑, 是触摸事件被合成了多次; 这里加 0.8s 冷却 + 固定锚点。
        static float _lastAlign = -999f;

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
            var cam = Camera.main;
            if (cam == null) return 0;

            // v0.73: 之前这里 NRE —— 有的卡父节点是 null(根级/正在销毁), GroupBy 拿到 null key 后
            // 取 g.Key.name 直接炸。这里先过滤掉已销毁/无父节点的卡, 再按父节点分组。
            // v0.80: v0.78 日志 `分组 待排=0 卡总数=0` 说明这层过滤把所有卡都丢了。
            // 原因: 这套游戏里**每张卡都挂在名为 "Stack..." 的父物体下**(单卡也是一个 Stack),
            // 而 v0.73 的 IsContainer() 把名字里带 "Stack" 的一律当"卡堆容器"跳过 → 一张都剩不下。
            // 改为只认定「真的叠在卡/卡包上」的卡需要跳过, 分组键用 transform.root(同一张桌面的根),
            // 这样单卡也会被收进同一个组里参与排版。
            var src = FindObjectsOfType<GameCard>(true);
            var alive = new List<GameCard>();
            foreach (var c in src)
            {
                if (c == null || c.gameObject == null) continue;
                if (!c.gameObject.activeInHierarchy) continue;
                var t = c.transform;
                if (t == null) continue;
                var p = t.parent;
                bool stacked = false;
                // 往上最多走两层: 卡叠卡(Stack 下还有一张卡) / 卡包上的预览卡
                for (int up = 0; up < 2 && p != null; up++)
                {
                    if (p.GetComponent<GameCard>() != null || p.GetComponent<Boosterpack>() != null) { stacked = true; break; }
                    p = p.parent;
                }
                if (stacked) continue;
                alive.Add(c);
            }
            // v0.81: v0.78 日志 `待排=0 卡总数=5` —— 5 张卡分成了 5 个单卡组, 每组 <2 被丢掉。
            // 这套游戏的卡各有各的 Stack 父物体(甚至根级), 按父节点分组永远凑不出 2 张。
            // 直接把场上所有自由卡当成一组做网格排版(卡包里/叠卡上的已经在上面过滤掉了)。
            // v0.85: v0.84 日志 `待排=1 卡总数=5` —— GroupBy(root) 之后只取了 .First(), 等于只排 1 张卡。
            // 这套游戏里每张自由卡的 root 各不相同(有的直接是根级), 所以不存在"共同父节点"可分组。
            // 直接把场上全部自由卡作为一组排版。
            var cards = new List<List<GameCard>>();
            if (alive.Count >= 2) cards.Add(alive);

            int moved = 0;
            PortLog.Write(Tag + "分组 待排=" + cards.Count + " 卡总数=" + alive.Count);
            foreach (var list in cards)
            {
                // 视线方向: 屏幕"上"对应世界的哪个水平方向
                // v0.88: 锚点不能取"当前重心" —— 每次重排都会把重心挪走, 连点几次就漂到天边。
                // 优先用当前桌板碰撞盒中心, 拿不到才退回重心。
                Vector3 center = Vector3.zero;
                bool hasCenter = false;
                try
                {
                    var wm = WorldManager.instance;
                    if (wm != null && wm.CurrentBoard != null && wm.CurrentBoard.WorldCollider != null)
                    {
                        var bc = wm.CurrentBoard.WorldCollider.bounds.center;
                        var ext = wm.CurrentBoard.WorldCollider.bounds.extents;
                        center = new Vector3(bc.x, bc.y, bc.z);
                        hasCenter = ext.x > 0.5f;
                    }
                }
                catch { }
                if (!hasCenter) center = list.Aggregate(Vector3.zero, (a, c) => a + c.transform.position) / list.Count;
                var vx = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
                var vz = Vector3.ProjectOnPlane(cam.transform.up, Vector3.up).normalized;
                if (vx.sqrMagnitude < 0.01f) vx = Vector3.right;
                if (vz.sqrMagnitude < 0.01f) vz = Vector3.forward;

                // 卡片尺寸(取包围盒)
                float cw = 0f, ch = 0f;
                foreach (var c in list)
                {
                    var col = c.GetComponentInChildren<Collider>();
                    var b = col != null ? col.bounds.size : new Vector3(1f, 0.02f, 1.45f);
                    // v0.88: 原来把两个轴向相加, 一张 1.0×1.45 的卡被算成 2.45 宽, 格距直接翻倍。
                    cw = Mathf.Max(cw, Mathf.Abs(Vector3.Dot(b, vx)));
                    ch = Mathf.Max(ch, Mathf.Abs(Vector3.Dot(b, vz)));
                }
                if (cw < 0.01f) cw = 1f;
                if (ch < 0.01f) ch = 1.4f;

                // 行高在屏幕上的像素(用来判定"同一行", 避免世界单位/像素混用)
                float rowPx = Mathf.Abs(cam.WorldToScreenPoint(center + vz * ch).y
                                      - cam.WorldToScreenPoint(center).y) * 0.6f;
                if (rowPx < 2f) rowPx = 2f;

                // 排序键先算好(行号 = 屏幕 y 按 rowPx 分桶), 避免比较函数本身不自洽导致 Sort 抛异常
                var keys = new Dictionary<GameCard, Vector2>();
                foreach (var c in list)
                {
                    var sp2 = cam.WorldToScreenPoint(c.transform.position);
                    keys[c] = new Vector2(Mathf.Round(-sp2.y / rowPx), sp2.x);
                }
                list.Sort((a, b) =>
                {
                    var ka = keys[a]; var kb = keys[b];
                    if (ka.x != kb.x) return ka.x.CompareTo(kb.x);
                    return ka.y.CompareTo(kb.y);
                });

                int n = list.Count;
                // v0.88: 6 张卡原来算成 4×2(4+2), 第二行只有 2 张还被单独居中 → 看着是斜的。
                int cols = Mathf.CeilToInt(Mathf.Sqrt(n));
                cols = Mathf.Clamp(cols, 1, n);
                int rows = Mathf.CeilToInt(n / (float)cols);
                float stepX = cw * 1.12f, stepZ = ch * 1.12f;

                // 落位高度用这批卡现有 y 的中位数: 硬编码 0 在岛屿/森林等抬高场地上会把卡压进地里
                var ys = list.Select(c => c.transform.position.y).OrderBy(v => v).ToList();
                float baseY = ys[ys.Count / 2];

                for (int i = 0; i < n; i++)
                {
                    int r = i / cols, c2 = i % cols;
                    // 栅格按 cols 固定居中, 最后一行不满也留在同一列上, 不再按 inRow 二次居中
                    float ox = (c2 - (cols - 1) * 0.5f) * stepX;
                    float oz = ((rows - 1) * 0.5f - r) * stepZ;
                    var target = center + vx * ox + vz * oz;
                    target.y = baseY;
                    var card = list[i];
                    try { card.SendToPosition(target); moved++; }
                    catch (Exception e1)
                    {
                        try { card.transform.position = target; moved++; }
                        catch (Exception e2)
                        {
                            PortLog.Write(Tag + "单卡落位失败 " + card.name + " " + e1.GetType().Name + "/" + e2.GetType().Name);
                        }
                    }
                }
                PortLog.Write(Tag + "组 (全场) 卡=" + n + " " + cols + "×" + rows
                    + " 格距=" + stepX.ToString("F2") + "/" + stepZ.ToString("F2"));
            }
            return moved;
        }
    }
}
