// PortStackProbe.cs — 叠卡"最下层卡牌变透明"取证 (v0.73)
//
// 现象: 卡牌反复叠放后, 最下面那张看起来半透明。端口里卡牌网格有 3 个材质槽:
//   0 CardEdge(Standard)  1 CardBack(Custom/CardBackShader)  2 CardFront(Custom/CardShaderTest, 带图标属性块)
// 只凭截图分不清是"面没画"(队列/深度)、"被别的半透明面盖住"、还是"颜色/贴图丢了",
// 所以这里在检测到卡叠卡时, 把最底层卡的材质槽逐项打印一次(着色器/队列/混合/颜色/贴图),
// 下一份日志就能直接定位, 不用靠猜。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StacklandsPort
{
    public class PortStackProbe : MonoBehaviour
    {
        const string Tag = "[PortStackProbe] ";
        static PortStackProbe _inst;
        readonly Dictionary<string, int> _seen = new Dictionary<string, int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("PortStackProbe");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _inst = go.AddComponent<PortStackProbe>();
        }

        IEnumerator Start()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                try { Scan(); } catch (System.Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name); }
            }
        }

        // v1.21: 真机现象 —— 叠卡时下层卡的"纸面"整块不见了, 只剩它的名字标签梯子浮在草地上。
        //   旧实现按 transform.parent 找叠卡, 但原版并不 reparent(只挪位置), 所以一条都没打。
        //   改用 GameCard.Parent/Child 关系, 从头卡往下走, 逐张打印: 位置/缩放/renderer 开关/bounds/
        //   材质槽/名字标签位置, 让"没画"和"画了但被盖住"一眼可分。
        bool _camLogged;

        void Scan()
        {
            var cards = FindObjectsOfType<GameCard>(true);
            for (int i = 0; i < cards.Length; i++)
            {
                var root = cards[i];
                if (root == null || !root.gameObject.activeInHierarchy) continue;
                if (root.Parent != null) continue;            // 从头卡开始
                int n = root.GetChildCount();
                if (n < 2) continue;
                string key = "root" + root.GetInstanceID();
                if (_seen.ContainsKey(key)) continue;
                _seen[key] = 1;

                var sb = new System.Text.StringBuilder();
                sb.Append(Tag).Append("叠卡链 张数=").Append(n + 1)
                  .Append(" 头卡=").Append(root.CardData != null ? root.CardData.Name : root.name);
                PortLog.Write(sb.ToString());

                if (!_camLogged)
                {
                    _camLogged = true;
                    var cams = FindObjectsOfType<Camera>(true);
                    for (int k = 0; k < cams.Length; k++)
                    {
                        var cam = cams[k];
                        if (cam == null || cam.cullingMask == 0) continue;
                        PortLog.Write(Tag + "相机 " + cam.name + " pos=" + cam.transform.position.ToString("F3")
                            + " rot=" + cam.transform.eulerAngles.ToString("F1")
                            + " ortho=" + cam.orthographic + " fov=" + cam.fieldOfView.ToString("F1")
                            + " near=" + cam.nearClipPlane + " far=" + cam.farClipPlane
                            + " mask=0x" + cam.cullingMask.ToString("X") + " depth=" + cam.depth);
                    }
                    var mr0 = root.GetComponentInChildren<MeshRenderer>(true);
                    PortLog.Write(Tag + "图层 rootLayer=" + root.gameObject.layer
                        + " rendererLayer=" + (mr0 != null ? mr0.gameObject.layer.ToString() : "?"));
                }

                var c = root;
                for (int d = 0; d < 4 && c != null; d++)
                {
                    var line = new System.Text.StringBuilder();
                    line.Append(Tag).Append("  [").Append(d).Append("] ")
                        .Append(c.CardData != null ? c.CardData.Name : c.name)
                        .Append(" pos=").Append(c.transform.position.ToString("F3"))
                        .Append(" scale=").Append(c.transform.lossyScale.ToString("F3"))
                        .Append(" child=").Append(c.Child != null ? "yes" : "no")
                        .Append(" rot=").Append(c.transform.eulerAngles.ToString("F1"))
                        .Append(" upY=").Append(c.transform.up.y.ToString("F3"))
                        .Append(" act=").Append(c.gameObject.activeInHierarchy)
                        .Append(" layer=").Append(c.gameObject.layer);
                    if (c.CardNameText != null)
                        line.Append(" nameY=").Append(c.CardNameText.transform.position.y.ToString("F3"))
                            .Append(" nameEn=").Append(c.CardNameText.enabled);
                    PortLog.Write(line.ToString());

                    // 每张卡下面到底挂了几个 renderer(卡面/卡背/阴影/高亮), 逐个打印 —— 这是判断
                    // "下层纸面没画" vs "画了但被某个半透明面盖住"的关键证据。
                    var rs = c.GetComponentsInChildren<MeshRenderer>(true);
                    for (int r = 0; r < rs.Length; r++)
                    {
                        var mr = rs[r];
                        if (mr == null) continue;
                        var mats = mr.sharedMaterials;
                        var sb2 = new System.Text.StringBuilder();
                        sb2.Append(Tag).Append("    R").Append(r).Append(" ").Append(mr.name)
                            .Append(" en=").Append(mr.enabled)
                            .Append(" y=").Append(mr.bounds.center.y.ToString("F3"))
                            .Append(" size=").Append(mr.bounds.size.ToString("F3"))
                            .Append(" q=").Append(mr.material != null ? mr.material.renderQueue : -1)
                            .Append(" shadow=").Append(mr.shadowCastingMode)
                            // v1.28: 关键判据 —— isVisible 是 Unity 渲染后按视锥+图层算出来的真实可见性,
                            //   true 却看不到 ⇒ 像素被丢弃(剔除/深度/shader); false ⇒ 被视锥或 cullingMask 剔掉。
                            .Append(" vis=").Append(mr.isVisible)
                            .Append(" layer=").Append(mr.gameObject.layer)
                            .Append(" sLayer=").Append(mr.sortingLayerName)
                            .Append(" mdisc=").Append(mr.material != null && mr.material.shader != null && mr.material.shader.isSupported ? "ok" : "bad");
                        for (int m = 0; m < mats.Length; m++)
                            sb2.Append(" | ").Append(m).Append("=")
                                .Append(mats[m] != null && mats[m].shader != null ? mats[m].shader.name : "null");
                        // v1.27: 下层卡"看着透明"最可能是每张卡自己的颜色 alpha 不同 —— 这里把
                        //   MaterialPropertyBlock 里的 _Color/_Color2 连同 alpha 一起打出来(每材质各一份)。
                        var pb = new MaterialPropertyBlock();
                        for (int m = 0; m < mats.Length; m++)
                        {
                            if (mats[m] == null || !mats[m].HasProperty("_Color")) continue;
                            mr.GetPropertyBlock(pb, m);
                            Color c0 = pb.GetColor("_Color");
                            Color c2 = pb.GetColor("_Color2");
                            sb2.Append(" | m").Append(m).Append(" _Color.a=").Append(c0.a.ToString("F3"))
                                .Append(" _Color2.a=").Append(c2.a.ToString("F3"));
                        }
                        PortLog.Write(sb2.ToString());
                    }
                    if (d > 0) StartCoroutine(Flash(c));
                    c = c.Child;
                }
            }
        }

        // v1.28 A/B: 把下层卡卡面材质槽的 _Color 临时涂成洋红 1.5 秒。
        //   用户看得见洋红条 ⇒ 几何/材质/shader 都在出像素, 问题只在颜色/光照;
        //   看不到洋红 ⇒ 那块几何根本没被提交(剔除/深度/背面), 继续查 vis 字段。
        IEnumerator Flash(GameCard c)
        {
            var mr = c.CardRenderer;
            if (mr == null) yield break;
            var mats = mr.sharedMaterials;
            int idx = -1;
            for (int m = 0; m < mats.Length; m++)
                if (mats[m] != null && mats[m].shader != null && mats[m].shader.name.Contains("CardShaderTest")) idx = m;
            if (idx < 0) yield break;
            var oldBlock = new MaterialPropertyBlock();
            mr.GetPropertyBlock(oldBlock, idx);
            var pb2 = new MaterialPropertyBlock();
            pb2.SetColor("_Color", new Color(1f, 0f, 1f, 1f));
            pb2.SetColor("_Color2", new Color(1f, 0f, 1f, 1f));
            pb2.SetColor("_BorderColor", new Color(1f, 0f, 1f, 1f));
            mr.SetPropertyBlock(pb2, idx);
            PortLog.Write(Tag + "洋红测试 下层卡=" + (c.CardData != null ? c.CardData.Name : c.name) + " 涂色 1.5s");
            yield return new WaitForSecondsRealtime(1.5f);
            mr.SetPropertyBlock(oldBlock, idx);
            PortLog.Write(Tag + "洋红测试 已还原");
        }
    }
}
