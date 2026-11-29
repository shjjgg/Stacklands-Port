using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace StacklandsPort
{
    /// <summary>
    /// v1.19: 刘海/挖孔真正避让。
    ///
    /// v1.18 的做法是把 Canvas 根 RectTransform 的 anchorMin/Max 收进 Screen.safeArea。
    /// 日志直接证伪: "safeArea 内收画布 1 个" 之后 0.5 秒又变成 "内收画布 0 个" ——
    /// ScreenSpaceOverlay 画布的 RectTransform 由 Unity 每帧按屏幕尺寸重置, 改 anchor 无效,
    /// 所以 UI 一直画在满屏, 左边任务栏压在挖孔下面。
    ///
    /// 改法: 在每个顶级画布下插一层 "PortSafeArea" 子节点(anchor = safeArea 比例, offset=0),
    /// 把画布原有的子节点整体搬进这一层。画布本身仍满屏, 缩放/比例一点不变, 只是内容的可用矩形
    /// 变成安全区。之后新创建的 UI 也会被每秒搬一次, 保证不漏。
    /// </summary>
    public static class PortSafeArea
    {
        const string Tag = "[PortSafeArea] ";
        const string WrapperName = "PortSafeArea";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortSafeArea]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        internal sealed class Runner : MonoBehaviour
        {
            void Start()
            {
                // v1.23: 暂停内收。v1.22 真机反馈 —— 画布内容被搬进安全区后, 左侧留出 108px 空白条,
                // 直接露出背后的 3D 场景(用户: "刘海屏那边怎么出现 Unity 场景了")。宁可压一点挖孔,
                // 也不能露场景, 所以退回满屏布局, 内收逻辑整段停用(Apply 代码保留, 以后做逐元素避让再接)。
                PortLog.Write(Tag + "安全区内收已停用(退回满屏布局, v1.23)");
            }

#if false
            IEnumerator OldLoop_Disabled()
            {
                yield return null;
                int tick = 0;
                while (true)
                {
                    try { Apply(); } catch (System.Exception e) { PortLog.Write(Tag + "失败 " + e.GetType().Name + " " + e.Message); }
                    tick++;
                    yield return new WaitForSecondsRealtime(tick < 90 ? 1f : 3f);
                }
            }
#endif

            static void Apply()
            {
                if (Screen.width <= 0 || Screen.height <= 0) return;
                var sa = Screen.safeArea;
                float sx = Screen.width, sy = Screen.height;
                var amin = new Vector2(sa.xMin / sx, sa.yMin / sy);
                var amax = new Vector2(sa.xMax / sx, sa.yMax / sy);
                bool inset = amin.x > 0.001f || amin.y > 0.001f || amax.x < 0.999f || amax.y < 0.999f;

                int canvases = 0, moved = 0;
                foreach (var c in Resources.FindObjectsOfTypeAll<Canvas>())
                {
                    if (c == null || c.gameObject == null) continue;
                    if (c.renderMode != RenderMode.ScreenSpaceOverlay &&
                        c.renderMode != RenderMode.ScreenSpaceCamera) continue;
                    if (c.transform.parent != null) continue;         // 只处理顶级画布
                    var root = c.GetComponent<RectTransform>();
                    if (root == null) continue;

                    var w = root.Find(WrapperName) as RectTransform;
                    if (!inset)
                    {
                        if (w != null) { w.anchorMin = Vector2.zero; w.anchorMax = Vector2.one; w.offsetMin = Vector2.zero; w.offsetMax = Vector2.zero; }
                        continue;
                    }

                    if (w == null)
                    {
                        var go = new GameObject(WrapperName, typeof(RectTransform));
                        w = (RectTransform)go.transform;
                        w.SetParent(root, false);
                        w.SetSiblingIndex(0);
                    }
                    w.anchorMin = amin;
                    w.anchorMax = amax;
                    w.offsetMin = Vector2.zero;
                    w.offsetMax = Vector2.zero;

                    // 把画布直属子节点搬进安全区层(保持相对顺序)
                    for (int i = root.childCount - 1; i >= 0; i--)
                    {
                        var ch = root.GetChild(i);
                        if (ch == w) continue;
                        if (ch.GetComponent<Canvas>() != null) continue;   // 嵌套画布自己管自己
                        ch.SetParent(w, false);
                        moved++;
                    }
                    canvases++;
                }

                if (canvases != _lastCanvases || moved != _lastMoved)
                {
                    _lastCanvases = canvases; _lastMoved = moved;
                    PortLog.Write(Tag + (inset ? "safeArea 层就绪 画布=" : "满屏无需内收 画布=") + canvases
                        + " 本帧搬入子节点=" + moved + " safe=" + Mathf.RoundToInt(sa.xMin) + "," + Mathf.RoundToInt(sa.yMin)
                        + " " + Mathf.RoundToInt(sa.width) + "x" + Mathf.RoundToInt(sa.height));
                }
            }

            static int _lastCanvases = -1, _lastMoved = -1;
        }
    }
}
