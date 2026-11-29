using System.Collections;
using UnityEngine;

namespace StacklandsPort
{
    /// <summary>
    /// 卡包行几何取证 (v1.06)。
    /// 现场问题: 顶排 8 个 BoosterBuyBox 的黑板在手机上连成一整条(宽 1525px / 屏宽 2358 = 65%),
    /// 原版新档同位置是 8 张分开的黑卡 + 绿缝。
    /// 已从日志拿到: 每块 _Rect.zw = (0.81, 1.0)、相邻 local 间距 = 0.8 —— 间距 &lt; 宽度, 于是必然相接。
    /// 这里把"世界尺寸"补上: 同一 parent 下 children 的 Renderer.bounds、Distance、TotalWidth,
    /// 以及一张真实卡牌的 Renderer.bounds, 用比值判断到底是黑板大、还是间距小。
    /// </summary>
    public static class PortPackLineProbe
    {
        const string Tag = "[PortPackLine] ";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortPackLineProbe]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        internal sealed class Runner : MonoBehaviour
        {
            IEnumerator Start()
            {
                yield return new WaitForSecondsRealtime(8f);
                Dump("8s");
                yield return new WaitForSecondsRealtime(12f);
                Dump("20s");
            }

            static void Dump(string when)
            {
                try
                {
                    // 参考: 一张在场上卡牌的世界宽度
                    float cardW = 0f, cardH = 0f;
                    foreach (var c in UnityEngine.Object.FindObjectsOfType<GameCard>())
                    {
                        if (c == null || !c.gameObject.activeInHierarchy || c.CardRenderer == null) continue;
                        var b = c.CardRenderer.bounds.size;
                        cardW = b.x; cardH = b.z > 0.01f ? b.z : b.y;
                        var mf = c.CardRenderer.GetComponent<MeshFilter>();
                        PortLog.Write(Tag + when + " 参考卡牌 scale=" + c.transform.localScale.x.ToString("F3") +
                                      " rendererScale=" + c.CardRenderer.transform.localScale.x.ToString("F3") +
                                      " mesh=" + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + ":" + mf.sharedMesh.bounds.size.ToString("F2") : "none") +
                                      " bounds=" + cardW.ToString("F3") + "x" + cardH.ToString("F3"));
                        break;
                    }
                    PortLog.Write(Tag + when + " 参考卡牌 bounds=" + cardW.ToString("F3") + "x" + cardH.ToString("F3"));

                    int n = 0;
                    foreach (var pl in UnityEngine.Object.FindObjectsOfType<CreatePackLine>())
                    {
                        if (pl == null || !pl.gameObject.activeInHierarchy) continue;
                        n++;
                        if (n > 2) break;
                        PortLog.Write(Tag + when + " 行@" + Path(pl.transform) +
                                      " Distance=" + pl.Distance.ToString("F3") +
                                      " TotalWidth=" + pl.TotalWidth.ToString("F3") +
                                      " child=" + pl.transform.childCount +
                                      " lossy=" + pl.transform.lossyScale.x.ToString("F3"));
                        int k = 0;
                        for (int i = 0; i < pl.transform.childCount && k < 4; i++)
                        {
                            var ch = pl.transform.GetChild(i);
                            if (!ch.gameObject.activeInHierarchy) continue;
                            var r = ch.GetComponent<Renderer>();
                            string sz = r != null ? r.bounds.size.x.ToString("F3") + "x" + r.bounds.size.z.ToString("F3") : "noR";
                            PortLog.Write(Tag + when + "   [" + i + "]" + ch.name + " local=" + ch.localPosition.x.ToString("F3") +
                                          " world=" + ch.position.x.ToString("F3") + " worldSize=" + sz +
                                          " lossy=" + ch.lossyScale.x.ToString("F3") + "," + ch.lossyScale.y.ToString("F3"));
                            // v1.09: 卡包盒的世界尺寸 = Rect 尺寸 x 预制体缩放(0.75), 这里把两者都打出来核对
                            foreach (var mr in ch.GetComponentsInChildren<MeshRenderer>(true))
                            {
                                var mm = mr.sharedMaterial;
                                string rect = "n/a";
                                if (mm != null && mm.HasProperty("_Rect"))
                                {
                                    var v4 = mm.GetVector("_Rect");
                                    rect = v4.z.ToString("F3") + "x" + v4.w.ToString("F3");
                                }
                                PortLog.Write(Tag + when + "      " + mr.name + " sh=" + (mm != null && mm.shader != null ? mm.shader.name : "null") +
                                              " rect=" + rect + " lossy=" + mr.transform.lossyScale.x.ToString("F3") +
                                              " mesh=" + (mr.GetComponent<MeshFilter>() != null && mr.GetComponent<MeshFilter>().sharedMesh != null
                                                          ? mr.GetComponent<MeshFilter>().sharedMesh.name + ":" + mr.GetComponent<MeshFilter>().sharedMesh.bounds.size.ToString("F2")
                                                          : "none"));
                            }
                            k++;
                        }
                    }
                    PortLog.Write(Tag + when + " 行数=" + n);
                }
                catch (System.Exception e) { PortLog.Write(Tag + "异常 " + e.Message); }
            }

            static string Path(Transform t)
            {
                string s = t.name;
                while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
                return s;
            }
        }
    }
}
