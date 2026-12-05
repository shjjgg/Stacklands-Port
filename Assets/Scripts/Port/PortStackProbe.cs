// PortStackProbe.cs — 叠卡"最下层卡牌变透明"取证 (v0.73)
//
// 现象: 卡牌反复叠放后, 最下面那张看起来半透明。端口里卡牌网格有 3 个材质槽:
//   0 CardEdge(Standard)  1 CardBack(Custom/CardBackShader)  2 CardFront(Custom/CardShaderTest, 带图标属性块)
// 只凭截图分不清是"面没画"(队列/深度)、"被别的半透明面盖住"、还是"颜色/贴图丢了",
// 所以这里在检测到卡叠卡时, 把最底层卡的材质槽逐项打印一次(着色器/队列/混合/颜色/贴图),
// 下一份日志就能直接定位, 不用靠猜。
using System;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace StacklandsPort
    {
    // v1.45: 取证开关。Heavy=true 才跑"关 renderer / 换材质 / 改属性块 / 相机渲 RT"那套重探针,
    //   默认关 —— 那套在真机上会把渲染状态搞脏并掉帧(用户报"卡牌和卡包渲染都崩了")。
    public static class PortProbeFlags
    {
        public static bool Heavy = false;
        // v1.52: 抓帧类取证(Profile/LightDepth 等需要 cam.Render 的那一类), 默认关
        public static bool Framebuffer = false;
        // v1.53: 隔离渲染判定(零副作用: 只往离屏 RT 里 DrawRenderer, 不进主相机、不动场景对象), 每进程一次
        public static bool Isolated = true;
    }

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
            LogDepthFormatOnce();
            while (true)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                try { Scan(); } catch (System.Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name); }
            }
        }

        // v1.49: 一次性打印"这台机的深度到底几位 + 相机 near/far"。
        //   叠卡吞纸面的机理是"卡面离地 0.010 与地板并列进同一档深度", 并列与否完全取决于位数和 near:
        //   反 Z 深度在 z 处的 1 LSB = z² / (near · 2^bits)。拿到位数和 near 就能把它算死:
        //     16 位 + near 0.3, z=13 ⇒ 0.0086 m(与 0.010 同档, 就是真凶)
        //     24 位 ⇒ 3.4e-5 m(差 300 档, 不可能并列)
        bool _fmtLogged;
        void LogDepthFormatOnce()
        {
            if (_fmtLogged) return;
            _fmtLogged = true;
            try
            {
                var df = SystemInfo.GetGraphicsFormat(UnityEngine.Experimental.Rendering.DefaultFormat.DepthStencil);
                PortLog.Write(Tag + "深度格式 DepthStencil=" + df
                    + " RT.Depth=" + SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth)
                    + " AA=" + QualitySettings.antiAliasing);
            }
            catch (Exception e) { PortLog.Write(Tag + "深度格式 查询异常 " + e.GetType().Name); }
            try
            {
                var cam = Camera.main;
                if (cam != null)
                    PortLog.Write(Tag + "相机 " + cam.name + " near=" + cam.nearClipPlane.ToString("F4")
                        + " far=" + cam.farClipPlane.ToString("F1")
                        + " fov=" + cam.fieldOfView.ToString("F1")
                        + " ortho=" + cam.orthographic + " depthMode=" + cam.depthTextureMode);
            }
            catch (Exception e) { PortLog.Write(Tag + "相机 查询异常 " + e.GetType().Name); }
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

                var wm = WorldManager.instance;
                if (wm != null)
                    PortLog.Write(Tag + "WorldManager CardOverlayOffset=" + wm.CardOverlayOffset.ToString("F4")
                        + " CollapsedCardOverlayOffset=" + wm.CollapsedCardOverlayOffset.ToString("F4")
                        + " CardOverlayHeightOffset=" + wm.CardOverlayHeightOffset.ToString("F4")
                        + " NearbyCardTarget=" + (wm.NearbyCardTarget != null ? "有" : "null")
                        + " DraggingCard=" + (wm.DraggingCard != null ? (wm.DraggingCard.CardData != null ? wm.DraggingCard.CardData.Name : "?") : "null"));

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
                            .Append(" nameEn=").Append(c.CardNameText.enabled)
                            .Append(" nameZ=").Append(c.CardNameText.transform.position.z.ToString("F3"));
                    // v1.33: 决定"露出多少"的东西全在这几个状态位里 —— 原版 SetToParentPosition 用的是
                    //   Parent.position + (0, CardOverlayHeightOffset, -CardOverlayOffset), 而 IsCollapsed(拖拽中 /
                    //   附近有落点 / 堆>=10张) 会换成 CollapsedCardOverlayOffset(=0.02, 只有 0.12 的 1/6)。
                    //   若 BeingDragged 卡死在 true, 整条叠卡链就永远按 0.02 摆 → 每条带子只剩两三个像素。
                    line.Append(" Parent=").Append(c.Parent != null ? (c.Parent.CardData != null ? c.Parent.CardData.Name : "?") : "null")
                        .Append(" collapsed=").Append(c.IsCollapsed)
                        .Append(" dragged=").Append(c.BeingDragged)
                        .Append(" cnt=").Append(c.GetChildCount())
                        .Append(" tgt=").Append(c.TargetPosition.ToString("F3"));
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
                            .Append(" c=").Append(FmtV3(mr.bounds.center))
                            .Append(" lpos=").Append(FmtV3(mr.transform.position))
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
                            // v1.32: 只打 alpha 已经不够 —— 下层卡"看不见"如果是属性块与最前卡不同(底色/图标/破损),
                            //   就会正好把纸面刷成背景色。这里把槽 2 的整套属性连贴图名一起记下来逐卡对比。
                            if (m == 2)
                            {
                                sb2.Append(" C0=").Append(FmtColor(pb.GetColor("_Color")))
                                    .Append(" C2=").Append(FmtColor(pb.GetColor("_Color2")))
                                    .Append(" CI=").Append(FmtColor(pb.GetColor("_IconColor")))
                                    .Append(" CB=").Append(FmtColor(pb.GetColor("_BorderColor")))
                                    .Append(" uv=").Append(FmtVec(pb.GetVector("_IconUV")))
                                    .Append(" foil=").Append(pb.GetFloat("_Foil").ToString("F2"))
                                    .Append(" dmg=").Append(pb.GetFloat("_Damaged").ToString("F2"))
                                    .Append(" hsec=").Append(pb.GetFloat("_HasSecondaryIcon").ToString("F2"))
                                    .Append(" chest=").Append(pb.GetFloat("_IsChest").ToString("F2"))
                                    .Append(" icon=").Append(TexName(pb, "_IconTex"))
                                    .Append(" main=").Append(TexName(pb, "_MainTex"))
                                    .Append(" sec=").Append(TexName(pb, "_SecondaryTex"));
                            }
                        }
                        PortLog.Write(sb2.ToString());
                    }
                    if (EnableAB && d > 0) { StartCoroutine(Flash(c)); StartCoroutine(ABTest(root)); }
                    c = c.Child;
                }

                // v1.35 每条链只打一次被动剖面(不动物体)
                // v1.52: 剖面会调 cam.Render 抓帧(每叠一次就多渲一帧, 真机上就是"卡几秒"的来源之一),
                //   默认关闭, 只保留零成本的被动打印。
                if (PortProbeFlags.Isolated && !_isolatedDone)
                {
                    _isolatedDone = true;
                    var rl = new List<Renderer>();
                    var c2 = root; while (c2 != null) { var rr = c2.GetComponent<Renderer>(); if (rr != null) rl.Add(rr); c2 = c2.Child; }
                    try { IsolatedDraw(Camera.main, rl); } catch (Exception e) { PortLog.Write(Tag + "隔离判定异常 " + e.GetType().Name + " " + e.Message); }
                    _strictDone = true;
                    try { StrictCapture(Camera.main); } catch (Exception e) { PortLog.Write(Tag + "严格抓取异常 " + e.GetType().Name + " " + e.Message); }
                }
                if (PortProbeFlags.Framebuffer) { try { StartCoroutine(Profile(root)); } catch { } }
            }
        }


        static bool _isolatedDone;
        static bool _strictDone;

        // v1.53 隔离判定: 把每张卡的 3 个子网格分别用纯色 Unlit 画进离屏 RT(只调 Graphics.ExecuteCommandBuffer,
        //   不改任何场景对象/材质/相机状态), 再在 3 处取样点上读像素。
        //   目的: 一次性回答"下层卡的纸面几何到底有没有盖住那条露出来的带子"。
        void IsolatedDraw(Camera cam, List<Renderer> rds)
        {
            if (rds == null || rds.Count < 2) { PortLog.Write(Tag + "隔离判定: 链上不足 2 张, 跳过"); return; }
            RenderTexture rt = null;
            Material mat = null;
            Texture2D tex = null;
            CommandBuffer cb = new CommandBuffer();
            try
            {
                int w = Mathf.Min(Screen.width, 1280);
                int h = Mathf.Min(Screen.height, 720);
                rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                var sh = Shader.Find("Port/Solid");
                if (sh == null) { PortLog.Write(Tag + "隔离判定: 找不到 Port/Solid (Resources 未打进包)"); return; }
                mat = new Material(sh);
                
                cb.SetRenderTarget(rt);
                cb.ClearRenderTarget(true, true, Color.black);
                cb.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix);
                for (int k = 0; k < rds.Count && k < 3; k++)
                {
                    var r = rds[k];
                    if (r == null) continue;
                    Color col = (k == 0) ? Color.red : (k == 1 ? Color.green : Color.blue);
                    mat.SetColor("_Color", col);
                    int subs = (r is MeshRenderer && r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null)
                        ? r.GetComponent<MeshFilter>().sharedMesh.subMeshCount : 1;
                    for (int si = 0; si < subs; si++)
                    {
                        // 子网格用亮度区分: 0=暗 1=中 2=亮, 与卡序号的正色叠加
                        mat.SetColor("_Color", new Color(col.r, col.g, col.b) * (0.35f + 0.32f * si));
                        cb.DrawRenderer(r, mat, si);
                    }
                    PortLog.Write(Tag + "隔离判定 卡" + k + " 路径=" + PathOf(r.transform) + " subs=" + subs
                        + " isVisible=" + (r.isVisible ? 1 : 0) + " lossyScale=" + FmtVec(r.transform.lossyScale)
                        + " 顶点=" + ((r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null) ? r.GetComponent<MeshFilter>().sharedMesh.vertexCount : -1));
                }
                Graphics.ExecuteCommandBuffer(cb);

                tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                tex.Apply();
                RenderTexture.active = null;
                var px = tex.GetPixels();
                int painted = 0;
                for (int i = 0; i < px.Length; i++) if (px[i].r > 0.05f || px[i].g > 0.05f || px[i].b > 0.05f) painted++;
                PortLog.Write(Tag + "隔离判定 RT=" + w + "x" + h + " 着色像素=" + painted + "/" + px.Length);

                for (int k = 0; k < rds.Count && k < 3; k++)
                {
                    var b = rds[k].bounds;
                    // 该卡露出来的那条带子: 紧贴它的 z 顶沿往下 0.06
                    Vector3 wp = new Vector3(b.center.x, b.center.y, b.max.z - 0.06f);
                    Vector3 sp = cam.WorldToScreenPoint(wp);
                    int xx = Mathf.RoundToInt(sp.x * (w / (float)cam.pixelWidth));
                    int yy = Mathf.RoundToInt(sp.y * (h / (float)cam.pixelHeight));
                    Color got = tex.GetPixel(xx, yy);
                    PortLog.Write(Tag + "隔离判定 取样 卡" + k + " 世界=" + FmtVec(wp) + " RT=(" + xx + "," + yy + ") rgb=" + FmtColor(got) + " 判读=" + Verdict(got, k));
                }
            }
            finally
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
                if (mat != null) UnityEngine.Object.Destroy(mat);
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                cb.Release();
            }
        }

        // v1.55 严格抓取: 同一时刻取两份像素证据并逐卡对账
        //   A) 实帧: cam.Render() 一次进 RT(只一次, 取完立刻恢复 targetTexture), 记录每张卡"脸上"采到的颜色
        //   B) 隔离: 只画该卡 3 个子网格到另一张 RT(纯色, 不进主相机), 记录同一点"有没有几何"
        //   → 产出 4 象限: 有几何+实帧有纸 = 正常; 有几何+实帧地板 = 被丢弃/被挡; 无几何 = 没提交。
        void StrictCapture(Camera cam)
        {
            if (cam == null) { PortLog.Write(Tag + "严格抓取: 无相机"); return; }
            var mrs = new List<MeshRenderer>();
            var all = UnityEngine.Object.FindObjectsOfType<MeshRenderer>();
            for (int i = 0; i < all.Length; i++)
            {
                var m = all[i];
                if (m == null || m.gameObject.name != "Card") continue;
                if (!m.enabled || !m.gameObject.activeInHierarchy) continue;
                mrs.Add(m);
            }
            PortLog.Write(Tag + "严格抓取: 场景里可见 Card renderer=" + mrs.Count);
            if (mrs.Count == 0) return;

            RenderTexture rtA = null, rtB = null, rtC = null;
            Texture2D texA = null, texB = null, texC = null;
            var others = new List<MeshRenderer>();
            Material mat = null;
            CommandBuffer cb = new CommandBuffer();
            RenderTexture prev = cam.targetTexture;
            try
            {
                int w = Mathf.Min(Screen.width, 1024), h = Mathf.Min(Screen.height, 480);
                rtA = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rtA;
                cam.Render();
                cam.targetTexture = prev;
                texA = new Texture2D(w, h, TextureFormat.RGBA32, false);
                RenderTexture.active = rtA;
                texA.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                texA.Apply();
                RenderTexture.active = null;

                // 背景色 = 四角里出现最多的颜色(地板)
                Color bg = texA.GetPixel(2, 2);
                int[] cand = { 0, 1 };
                PortLog.Write(Tag + "严格抓取 背景色(左上角)=" + FmtColor(bg)
                    + " 相机clearFlags=" + cam.clearFlags + " bgColor=" + FmtColor(cam.backgroundColor)
                    + " 视口=" + w + "x" + h + " camPixel=" + cam.pixelWidth + "x" + cam.pixelHeight + " rect=" + cam.rect);

                var sh = Shader.Find("Port/Solid");
                if (sh == null) { PortLog.Write(Tag + "严格抓取: Port/Solid 缺失"); return; }
                mat = new Material(sh);
                rtB = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                cb.SetRenderTarget(rtB);
                cb.ClearRenderTarget(true, true, Color.black);
                cb.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix);
                for (int i = 0; i < mrs.Count && i < 24; i++)
                {
                    var m = mrs[i];
                    var mf = m.GetComponent<MeshFilter>();
                    int subs = (mf != null && mf.sharedMesh != null) ? mf.sharedMesh.subMeshCount : 1;
                    for (int si = 0; si < subs; si++)
                    {
                        float v = 0.3f + 0.25f * si;             // 子网格各不相同
                        mat.SetColor("_Color", new Color(1f * v, 1f * v + 0.02f, 1f * v + 0.04f));
                        cb.DrawRenderer(m, mat, si);
                    }
                }
                Graphics.ExecuteCommandBuffer(cb);
                texB = new Texture2D(w, h, TextureFormat.RGBA32, false);
                RenderTexture.active = rtB;
                texB.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                texB.Apply();
                RenderTexture.active = null;

                // v1.57: 关掉除卡之外所有 MeshRenderer 再抓一帧 => 顶带若有"纸"就是被地板盖, 若仍是背景就是卡自己没写
                foreach (var mr2 in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
                {
                    if (mr2 == null || !mr2.enabled || !mr2.gameObject.activeInHierarchy) continue;
                    if (mrs.Contains(mr2)) continue;
                    mr2.enabled = false; others.Add(mr2);
                }
                PortLog.Write(Tag + "严格抓取 只留卡: 关掉非卡 MeshRenderer=" + others.Count);
                rtC = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rtC; cam.Render(); cam.targetTexture = prev;
                texC = new Texture2D(w, h, TextureFormat.RGBA32, false);
                RenderTexture.active = rtC;
                texC.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                texC.Apply();
                RenderTexture.active = null;
                foreach (var mr2 in others) if (mr2 != null) mr2.enabled = true;
                others.Clear();
                Color bgC = texA.GetPixel(2, 2);

                // v1.59 A/B: 把前 3 张卡的"正面槽"(最后一个材质槽)临时换成 Port/Solid 品红, 再抓一帧。
                // 顶带出现品红 => 几何+队列都到光栅器了, 问题在卡自身 shader; 仍为背景 => 根本没画到那儿。
                Material[] forced = new Material[3];
                RenderTexture rtD = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                Material pink = new Material(Shader.Find("Port/Solid"));
                pink.SetColor("_Color", new Color(1f, 0f, 1f, 1f));
                for (int i = 0; i < 3 && i < mrs.Count; i++)
                {
                    var mm = mrs[i].sharedMaterials;
                    if (mm == null || mm.Length < 2) continue;
                    forced[i] = mm[mm.Length - 1];
                    var nm2 = mm; nm2[nm2.Length - 1] = pink; mrs[i].sharedMaterials = nm2;
                }
                cam.targetTexture = rtD; cam.Render(); cam.targetTexture = prev;
                var texD = new Texture2D(w, h, TextureFormat.RGBA32, false);
                RenderTexture.active = rtD; texD.ReadPixels(new Rect(0, 0, w, h), 0, 0, false); texD.Apply(); RenderTexture.active = null;
                for (int i = 0; i < 3 && i < mrs.Count; i++)
                {
                    var b2 = mrs[i].bounds;
                    Vector3 p2 = new Vector3(b2.center.x, b2.center.y, b2.max.z - 0.06f);
                    Vector3 s2 = cam.WorldToScreenPoint(p2);
                    int dx = Mathf.Clamp(Mathf.RoundToInt(s2.x * (w / (float)cam.pixelWidth)), 0, w - 1);
                    int dy = Mathf.Clamp(Mathf.RoundToInt(s2.y * (h / (float)cam.pixelHeight)), 0, h - 1);
                    PortLog.Write(Tag + "严格抓取 品红AB 卡" + i + " 顶带=" + FmtColor(texD.GetPixel(dx, dy))
                        + ((texD.GetPixel(dx, dy).r > 0.8f && texD.GetPixel(dx, dy).g < 0.2f) ? "(几何到了, 卡自身shader有问题)" : "(没画到那儿: 几何/队列/被挡)"));
                    var mm2 = mrs[i].sharedMaterials; mm2[mm2.Length - 1] = forced[i]; mrs[i].sharedMaterials = mm2;
                }
                UnityEngine.Object.Destroy(texD); RenderTexture.ReleaseTemporary(rtD); UnityEngine.Object.Destroy(pink);

                for (int i = 0; i < mrs.Count && i < 24; i++)
                {
                    var m = mrs[i];
                    var b = m.bounds;
                    string nm = CardNameOf(m.transform);
                    // 三个采样点: 顶带(上沿内 0.06) / 面心 / 底带
                    Vector3[] wp = {
                        new Vector3(b.center.x, b.center.y, b.max.z - 0.06f),
                        new Vector3(b.center.x, b.center.y, b.center.z),
                        new Vector3(b.center.x, b.center.y, b.min.z + 0.06f)
                    };
                    string[] tagpt = { "顶带", "面心", "底带" };
                    var sb = new StringBuilder();
                    sb.Append(Tag).Append("严格抓取 卡").Append(i).Append(" ").Append(nm)
                      .Append(" q=").Append(m.material != null ? m.material.renderQueue : -1)
                      .Append(" subs=").Append((m.GetComponent<MeshFilter>() != null && m.GetComponent<MeshFilter>().sharedMesh != null) ? m.GetComponent<MeshFilter>().sharedMesh.subMeshCount : 1)
                      .Append(" mats=").Append(m.sharedMaterials != null ? m.sharedMaterials.Length : 0)
                      .Append(" vis=").Append(m.isVisible ? 1 : 0).Append(" en=").Append(m.enabled ? 1 : 0)
                      .Append(" pos=").Append(FmtVec(b.center))
                      .Append(" VisualsActive=").Append(VisActiveOf(m)).Append(" rot=").Append(FmtVec(m.transform.eulerAngles))
                      .Append(" lpos=").Append(FmtVec(m.transform.position));
                    PortLog.Write(sb.ToString());
                    // v1.56: 沿 z 轴整条轮廓扫描(每条卡 24 点), P=有东西(纸) .=地板
                    {
                        var sbz = new StringBuilder();
                        int npz = 24;
                        for (int j = 0; j < npz; j++)
                        {
                            float t = j / (float)(npz - 1);
                            float zz = Mathf.Lerp(b.max.z - 0.02f, b.min.z + 0.02f, t);
                            Vector3 pz = new Vector3(b.center.x, b.center.y, zz);
                            Vector3 sz = cam.WorldToScreenPoint(pz);
                            if (sz.z <= 0f) { sbz.Append('?'); continue; }
                            int zx = Mathf.Clamp(Mathf.RoundToInt(sz.x * (w / (float)cam.pixelWidth)), 0, w - 1);
                            int zy = Mathf.Clamp(Mathf.RoundToInt(sz.y * (h / (float)cam.pixelHeight)), 0, h - 1);
                            Color cc = texA.GetPixel(zx, zy);
                            bool fl2 = (Mathf.Abs(cc.r - bg.r) < 0.02f && Mathf.Abs(cc.g - bg.g) < 0.02f && Mathf.Abs(cc.b - bg.b) < 0.02f);
                            sbz.Append(fl2 ? '.' : 'P');
                        }
                        PortLog.Write(Tag + "严格抓取 卡" + i + " " + nm + " 轮廓z(上→下)=" + sbz.ToString()
                            + " z范围=" + (b.max.z - 0.02f).ToString("F3") + ".." + (b.min.z + 0.02f).ToString("F3"));
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 sp = cam.WorldToScreenPoint(wp[k]);
                        if (sp.z <= 0f) continue;
                        int xx = Mathf.RoundToInt(sp.x * (w / (float)cam.pixelWidth));
                        int yy = Mathf.RoundToInt(sp.y * (h / (float)cam.pixelHeight));
                        xx = Mathf.Clamp(xx, 0, w - 1); yy = Mathf.Clamp(yy, 0, h - 1);
                        Color real = texA.GetPixel(xx, yy);
                        Color iso = texB.GetPixel(xx, yy);
                        bool isFloor = (Mathf.Abs(real.r - bg.r) < 0.02f && Mathf.Abs(real.g - bg.g) < 0.02f && Mathf.Abs(real.b - bg.b) < 0.02f);
                        bool hasGeo = iso.r > 0.02f || iso.g > 0.02f;
                        string q4 = hasGeo ? (isFloor ? "有几何/实帧是地板(被丢弃或被挡)" : "有几何/实帧有纸(正常)") : (isFloor ? "无几何/实帧地板(根本没提交)" : "无几何/实帧有东西(别的物体)");
                        Color onlyC = texC.GetPixel(xx, yy);
                        bool cIsBg = (Mathf.Abs(onlyC.r - bgC.r) < 0.02f && Mathf.Abs(onlyC.g - bgC.g) < 0.02f && Mathf.Abs(onlyC.b - bgC.b) < 0.02f);
                        PortLog.Write(Tag + "严格抓取 卡" + i + " " + nm + " " + tagpt[k]
                            + " RT=(" + xx + "," + yy + ") 实帧=" + FmtColor(real) + " 隔离=" + FmtColor(iso)
                            + " 只留卡=" + FmtColor(onlyC) + (cIsBg ? "(卡自己没写)" : "(卡有写!被地板盖)")
                            + " 判=" + q4);
                    }
                }
            }
            finally
            {
                cam.targetTexture = prev;
                if (texA != null) UnityEngine.Object.Destroy(texA);
                if (texB != null) UnityEngine.Object.Destroy(texB);
                if (texC != null) UnityEngine.Object.Destroy(texC);
                if (mat != null) UnityEngine.Object.Destroy(mat);
                if (rtA != null) RenderTexture.ReleaseTemporary(rtA);
                if (rtB != null) RenderTexture.ReleaseTemporary(rtB);
                if (rtC != null) RenderTexture.ReleaseTemporary(rtC);
                cb.Release();
                RenderTexture.active = null;
            }
        }

        static int VisActiveOf(Renderer r)
        {
            var gc = r.GetComponentInParent<GameCard>();
            if (gc == null || gc.Visuals == null) return -1;
            return gc.Visuals.gameObject.activeSelf ? 1 : 0;
        }

        static string CardNameOf(Transform t)
        {
            var gc = t.GetComponentInParent<GameCard>();
            if (gc != null && gc.CardData != null) return gc.CardData.Name;
            return t.parent != null ? t.parent.name : t.name;
        }

        static string Verdict(Color c, int k)
        {
            float r = c.r, g = c.g, b = c.b;
            if (r < 0.05f && g < 0.05f && b < 0.05f) return "无几何(黑)";
            if (r > g && r > b) return "卡0几何";
            if (g > r && g > b) return "卡1几何";
            if (b > r && b > g) return "卡2几何";
            return "混合/其他";
        }

        static string PathOf(Transform t)
        {
            string s = t.name; Transform p = t.parent;
            for (int i = 0; i < 4 && p != null; i++) { s = p.name + "/" + s; p = p.parent; }
            return s;
        }

        // v1.29 两组决定性 A/B(每次叠卡只跑一次, 顺序执行):
        //   A: 把下层卡的卡面材质槽换成纯洋红 Standard(自带自发光) 2 秒
        //      —— 看见洋红条 = 几何与像素管线都在, 只是颜色/深度/光照算错;
        //         看不见洋红 = 这块几何根本没被光栅化。
        //   B: A 之后把"最前面那张卡"的卡面 renderer 临时关 2 秒
        //      —— 若下层纸面这时冒出来, 说明前面那张卡在遮它(深度/排序问题);
        //         仍不出现, 说明下层卡从来就没画。
        static bool _abBusy;

        static Material MakeMagenta()
        {
            var sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            var m = new Material(sh != null ? sh : Shader.Find("Sprites/Default"));
            if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(1f, 0f, 1f, 1f));
            if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0f, 1f, 1f)); }
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        // v1.30: 不再靠人眼判读 —— 把相机重渲到一张 RT 上直接读像素,
        //   在日志里写下"下层卡条带那一点到底是什么颜色"的硬证据。
        // v1.35: A/B 实验(涂洋红/关前卡/抬高)会在真机上留下 2~3 秒的可见色块, 用户截图里已经拍到
        //   洋红卡片了。默认全关, 只保留被动取样。需要再做实验时把这里改成 true。
        static readonly bool EnableAB = false;

        // v1.35 被动剖面: 一个固定取样点(距上沿 0.045)只能回答"这一点有没有纸", 回答不了
        //   "每张卡纸面的上沿到底落在哪"。这里沿世界 z 从最上卡上沿外 0.20 开始, 每 0.02 打一个点
        //   往下走 30 个点, 每个点打印: 世界 z / 归属卡 index / 距该卡上沿多远 / 像素色。
        IEnumerator Profile(GameCard root)
        {
            Camera cam = Camera.main;
            if (cam == null) yield break;
            var rds = new List<Renderer>();
            var len = new List<float>();
            var c = root;
            int i = 0;
            while (c != null && i < 6)
            {
                var mr = c.CardRenderer;
                if (mr != null && mr.enabled) { rds.Add(mr); len.Add(0f); }
                c = c.Child; i++;
            }
            if (rds.Count < 2) yield break;
            string err;
            var tex = GrabFrame(cam, out err);
            if (tex == null) { PortLog.Write(Tag + "剖面取帧失败 " + err); yield break; }
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.Append(Tag).Append("剖面 链=").Append(rds.Count).Append(" 张");
                PortLog.Write(sb.ToString());
                for (int k = 0; k < rds.Count; k++)
                {
                    var b = rds[k].bounds;
                    string meshInfo = "?";
                    var mf = rds[k].GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        meshInfo = mf.sharedMesh.name + " 全长" + mf.sharedMesh.bounds.size.y.ToString("F3");
                        // v1.37: 逐 submesh 打顶点包围盒 —— 判定"下层纸面到底有没有几何"、
                        //   "最前那张卡的几何是不是比 bounds 多出 0.12"
                        var mesh = mf.sharedMesh;
                        if (!mesh.isReadable)
                        {
                            meshInfo += " 不可读(导入未开 Read/Write, 跳过顶点包围盒)";
                        }
                        else
                        {
                            var verts = mesh.vertices;
                            var sb2 = new System.Text.StringBuilder();
                            for (int sm = 0; sm < mesh.subMeshCount; sm++)
                            {
                                var idx = mesh.GetTriangles(sm);
                                if (idx == null || idx.Length == 0) { sb2.Append(" sm").Append(sm).Append("(0)"); continue; }
                                float y0 = 1e9f, y1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
                                for (int t = 0; t < idx.Length; t++)
                                {
                                    var v = verts[idx[t]];
                                    if (v.y < y0) y0 = v.y; if (v.y > y1) y1 = v.y;
                                    if (v.z < z0) z0 = v.z; if (v.z > z1) z1 = v.z;
                                }
                                sb2.Append(" sm").Append(sm).Append(" v").Append(idx.Length / 3)
                                    .Append(" y=").Append(y0.ToString("F3")).Append("~").Append(y1.ToString("F3"))
                                    .Append(" z=").Append(z0.ToString("F3")).Append("~").Append(z1.ToString("F3"));
                            }
                            meshInfo += sb2.ToString();
                        }
                    }
                    PortLog.Write(Tag + "  卡" + k + " bounds z=" + b.min.z.ToString("F3") + "~" + b.max.z.ToString("F3")
                        + " y=" + b.max.y.ToString("F3") + " 长" + b.size.z.ToString("F3") + " | mesh " + meshInfo);
                }
                float maxZ = float.MinValue;
                for (int k = 0; k < rds.Count; k++) maxZ = Mathf.Max(maxZ, rds[k].bounds.max.z);
                float px = rds[0].bounds.center.x;
                float py = rds[0].bounds.max.y + 0.002f;
                for (float z = maxZ + 0.20f; z > maxZ - 0.40f; z -= 0.02f)
                {
                    int owner = -1; float rel = 0f;
                    for (int k = 0; k < rds.Count; k++)
                    {
                        var b = rds[k].bounds;
                        if (z <= b.max.z && z >= b.min.z) { owner = k; rel = b.max.z - z; }
                    }
                    string lab = "剖面 z=" + z.ToString("F3") + " 属卡" + owner + " 距沿" + rel.ToString("F3");
                    SampleAt(tex, cam, new Vector3(px, py, z), lab);
                }
            }
            finally { if (tex != null) UnityEngine.Object.Destroy(tex); }

            // v1.45: 真机反馈"卡牌/卡包渲染崩了、单卡也变透明、买包卡几秒"。
            //   以往这些取证会临时关 renderer、换 sharedMaterials、改 MaterialPropertyBlock、
            //   还把相机渲到 RenderTexture(MSAA8+HDR+Vulkan), 都可能把渲染状态搞脏/掉帧。
            //   默认整段跳过, 只留一条零副作用路径: 用 CommandBuffer 在相机自己的渲染里读深度。
            if (!PortProbeFlags.Heavy)
            {
                if (PortProbeFlags.Framebuffer) yield return LightDepth(cam, rds);
                yield break;
            }

            // v1.36: 上面那一轮只能看到"露出来的 12cm"。要判断下层卡是"纸面根本不存在"还是
            //   "存在但被最前那张盖住", 必须把最前那张的 renderer 在**抓帧的那个 cam.Render() 期间**
            //   临时关掉 —— 抓帧走的是自己的一次 Render(), 屏幕那一帧由主相机随后正常渲染,
            //   所以整个过程不会出现可见闪烁。
            var lastMr = rds[rds.Count - 1];
            Vector3[] pts = null;
            try
            {
                float top = rds[0].bounds.max.z;
                float x0 = rds[0].bounds.center.x, y0 = rds[0].bounds.max.y + 0.002f;
                int n = 48;
                pts = new Vector3[n];
                for (int q = 0; q < n; q++) pts[q] = new Vector3(x0, y0, top + 0.10f - q * 0.02f);
            }
            catch { }
            if (pts == null || lastMr == null) yield break;
            bool prevEn = lastMr.enabled;
            Texture2D tex2 = null;
            try
            {
                lastMr.enabled = false;
                tex2 = GrabFrame(cam, out err);
            }
            finally { lastMr.enabled = prevEn; }
            if (tex2 == null) { PortLog.Write(Tag + "藏前卡取帧失败 " + err); yield break; }
            try
            {
                PortLog.Write(Tag + "藏前卡 已临时关掉卡" + (rds.Count - 1) + " 的 renderer 抓帧(仅 cam.Render 期间)");
                for (int q = 0; q < pts.Length; q++)
                    SampleAt(tex2, cam, pts[q], "藏前卡 z=" + pts[q].z.ToString("F3"));
            }
            finally { UnityEngine.Object.Destroy(tex2); }

            // v1.36: 若"藏前卡"之后那块仍是草地, 说明下层卡的纸面压根没被画。
            //   再抓一次: 藏前卡 + 其余卡的 _Color/_Color2 在属性块里改不透明洋红(只影响这一次
            //   cam.Render, 结束立刻还原, 屏幕那一帧不受影响)。洋红出现=纸面在画, 仍草地=没画。
            var snap = new MaterialPropertyBlock[rds.Count];
            for (int q = 0; q < rds.Count; q++) { snap[q] = new MaterialPropertyBlock(); rds[q].GetPropertyBlock(snap[q]); }
            Texture2D tex3 = null;
            try
            {
                lastMr.enabled = false;
                for (int q = 0; q < rds.Count - 1; q++)
                {
                    var pb = new MaterialPropertyBlock();
                    rds[q].GetPropertyBlock(pb);
                    pb.SetColor("_Color", new Color(1f, 0f, 1f, 1f));
                    pb.SetColor("_Color2", new Color(1f, 0f, 1f, 1f));
                    rds[q].SetPropertyBlock(pb);
                }
                tex3 = GrabFrame(cam, out err);
            }
            finally
            {
                lastMr.enabled = prevEn;
                for (int q = 0; q < rds.Count; q++) rds[q].SetPropertyBlock(snap[q]);
            }
            if (tex3 != null)
            {
                try
                {
                    PortLog.Write(Tag + "藏前卡+洋红 抓帧完毕");
                    for (int q = 0; q < pts.Length; q++)
                        SampleAt(tex3, cam, pts[q], "藏+洋红 z=" + pts[q].z.ToString("F3"));
                }
                finally { UnityEngine.Object.Destroy(tex3); }
            }

            // v1.37 四次抓帧: 只把"最前那张卡"的 slot0(Sides/Standard) 与 slot1(CardBack) 换成
            //   不写深度的全透明材质 —— 若下层条带这时出现, 就是这两个不可见的子网格把后面挡住了。
            Material clear = null;
            Texture2D tex4 = null;
            var origMats = lastMr.sharedMaterials;
            try
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    clear = new Material(sh);
                    clear.SetColor("_Color", new Color(0f, 0f, 0f, 0f));
                    var repl = (Material[])origMats.Clone();
                    if (repl.Length > 0) repl[0] = clear;
                    if (repl.Length > 1) repl[1] = clear;
                    lastMr.sharedMaterials = repl;
                }
                tex4 = GrabFrame(cam, out err);
            }
            finally
            {
                lastMr.sharedMaterials = origMats;
                if (clear != null) UnityEngine.Object.Destroy(clear);
            }
            if (tex4 != null)
            {
                try
                {
                    PortLog.Write(Tag + "前卡 slot0/1 换透明(不写深度) 抓帧完毕");
                    for (int q = 0; q < pts.Length; q++)
                        SampleAt(tex4, cam, pts[q], "透前slot01 z=" + pts[q].z.ToString("F3"));
                }
                finally { UnityEngine.Object.Destroy(tex4); }
            }

            // v1.38 逐对象剥离: 在最前那张卡的整棵子树里, 一次关一个 renderer, 每次抓帧取三点
            //   (z = 基卡上沿 -0.13/-0.20/-0.25, 正对"应露出下层纸面"的 0.12 条带)。
            //   谁关掉后那三点从草地变成纸面, 谁就是挡住后面那张卡的真实几何 —— 不再猜。
            if (PortProbeFlags.Heavy) yield return SlotProbe(cam, rds[rds.Count - 1], rds[0]);

            // v1.40 阴影/渲染路径归因(见 ShadowProbe 注释)
            if (PortProbeFlags.Heavy) yield return ShadowProbe(cam, rds[rds.Count - 1], rds[0]);

            // v1.41 换问法: 不依赖材质槽, 直接问"谁盖住了那个点"(见 WhoCovers 注释)
            if (PortProbeFlags.Heavy) yield return WhoCovers(cam, rds);

        }

        // v1.39/v1.40 把"颜色 pass 越界 / 阴影 / Deferred / depth bias"全排掉了, 但"关掉前卡
        // renderer 条带就复活"依旧成立。这一轮换两个不依赖材质槽的问法:
        //   A) 全场景反查: 上沿+0.06 那个点被哪些 renderer 的 AABB 覆盖 —— 逐个关掉, 谁一关
        //      颜色就变, 谁才是遮挡者。范围从前卡子树扩到整个场景(不再假设遮挡者在叠卡里)。
        //   B) ZTest Always 洋红: 前卡三个槽位换成"永远过深度测试 + 最后绘制"的洋红。
        //      洋红出现在上沿之上 = 几何真越界; 不出现 = 覆盖纯粹由深度造成。
        // 用户 v1.41 的补充: "放大缩小时渲染一闪, 不是完全隐藏" —— 这是两个面深度互相打架的
        //   典型症状(z-fight / 绘制顺序不稳定), 所以这次同时把每个候选的 renderQueue 打出来。
        // 取证有代价(每个候选一次全场景 Render), 每次会话只跑 2 条链, 候选封顶 10 个。
        static int _wcChains;

        IEnumerator WhoCovers(Camera cam, List<Renderer> rds)
        {
            if (rds == null || rds.Count < 2 || _wcChains >= 2) yield break;
            _wcChains++;
            string err = null;
            var front = rds[rds.Count - 1];
            var baseRd = rds[0];
            float x0 = baseRd.bounds.center.x, y0 = baseRd.bounds.max.y + 0.002f;
            float top = front.bounds.max.z;
            Vector3 pA = new Vector3(x0, y0, top + 0.10f);
            Vector3 pB = new Vector3(x0, y0, top + 0.06f);
            Vector3 pC = new Vector3(x0, y0, top - 0.10f);

            Texture2D tex = GrabFrame(cam, out err);
            if (tex == null) { PortLog.Write(Tag + "盖主 基线取帧失败 " + err); yield break; }
            Color a0 = Color.black, b0 = Color.black, c0 = Color.black;
            try { a0 = Pick(tex, cam, pA); b0 = Pick(tex, cam, pB); c0 = Pick(tex, cam, pC); }
            finally { UnityEngine.Object.Destroy(tex); }
            PortLog.Write(Tag + "盖主 链长=" + rds.Count + " 上沿z=" + top.ToString("F3")
                + " 基线 +0.10=" + FmtColor(a0) + " +0.06=" + FmtColor(b0) + " -0.10=" + FmtColor(c0));

            var all = UnityEngine.Object.FindObjectsOfType<Renderer>();
            var cand = new List<Renderer>();
            for (int i = 0; i < all.Length; i++)
            {
                var r = all[i];
                if (r == null || !r.enabled) continue;
                var b = r.bounds;
                b.Expand(0.03f);
                if (!b.Contains(pB)) continue;
                cand.Add(r);
            }
            PortLog.Write(Tag + "盖主 候选=" + cand.Count + " 场景renderer=" + all.Length);

            int dump = Mathf.Min(cand.Count, 10);
            for (int i = 0; i < dump; i++)
            {
                var r = cand[i];
                var mats = r.sharedMaterials;
                var sb = new System.Text.StringBuilder();
                for (int j = 0; j < mats.Length && j < 4; j++)
                {
                    if (mats[j] == null) { sb.Append(" null"); continue; }
                    var sh = mats[j].shader;
                    sb.Append(' ').Append(sh != null ? sh.name : "?").Append("(q=").Append(mats[j].renderQueue).Append(')');
                }
                PortLog.Write(Tag + "盖主 候选[" + i + "] " + PathOf(r) + " order=" + r.sortingOrder
                    + " z=" + r.bounds.min.z.ToString("F3") + "~" + r.bounds.max.z.ToString("F3")
                    + " y=" + r.bounds.max.y.ToString("F3") + " 材=" + sb.ToString());
            }

            for (int i = 0; i < dump; i++)
            {
                var r = cand[i];
                bool prev = r.enabled;
                Texture2D t2 = null;
                Color a1 = a0, b1 = b0, c1 = c0;
                try { r.enabled = false; t2 = GrabFrame(cam, out err); }
                finally { r.enabled = prev; }
                if (t2 != null)
                {
                    try { a1 = Pick(t2, cam, pA); b1 = Pick(t2, cam, pB); c1 = Pick(t2, cam, pC); }
                    finally { UnityEngine.Object.Destroy(t2); }
                }
                int d = Delta(a0, a1) + Delta(b0, b1) + Delta(c0, c1);
                PortLog.Write(Tag + "盖主 关[" + i + "] " + PathOf(r)
                    + " Δ=" + d + (d > 15 ? " ★" : "")
                    + " +0.10=" + FmtColor(a0) + "→" + FmtColor(a1)
                    + " +0.06=" + FmtColor(b0) + "→" + FmtColor(b1)
                    + " -0.10=" + FmtColor(c0) + "→" + FmtColor(c1));
            }

            // B) ZTest Always + 最后绘制: 只要前卡几何碰到那个点, 洋红就必须出来
            var orig = front.sharedMaterials;
            var mag = MakeMagenta();
            try
            {
                int zt = 0;
                if (mag.HasProperty("_ZTest")) { zt = mag.GetInt("_ZTest"); mag.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always); }
                mag.renderQueue = 3900;
                var arr = new Material[orig.Length];
                for (int j = 0; j < arr.Length; j++) arr[j] = mag;
                Texture2D t3 = null;
                try { front.sharedMaterials = arr; t3 = GrabFrame(cam, out err); }
                finally { front.sharedMaterials = orig; }
                if (t3 != null)
                {
                    try
                    {
                        PortLog.Write(Tag + "盖主 ZTestAlways 抓帧完毕 slots=" + orig.Length + " 原ZTest=" + zt + " q=" + mag.renderQueue);
                        SampleAt(t3, cam, pA, "盖主 Always +0.10");
                        SampleAt(t3, cam, pB, "盖主 Always +0.06");
                        SampleAt(t3, cam, new Vector3(x0, y0, top + 0.02f), "盖主 Always +0.02");
                        SampleAt(t3, cam, pC, "盖主 Always -0.10");
                    }
                    finally { UnityEngine.Object.Destroy(t3); }
                }
                else PortLog.Write(Tag + "盖主 ZTestAlways 取帧失败 " + err);
            }
            finally { UnityEngine.Object.Destroy(mag); }
            PortLog.Write(Tag + "盖主 结束");
        }

        static float EyeOf(Vector3 world, Camera cam)
        {
            return Vector3.Dot(world - cam.transform.position, cam.transform.forward);
        }

        static float DecodeEye(Color c) { return c.r * 255f + c.g; }

        // v1.45 轻量深度直读(零副作用):
        //   * 不改任何 renderer / 材质 / 属性块;
        //   * 不改 cam.targetTexture —— 相机照常往屏幕画, 我们只在它的渲染管线里插一段
        //     CommandBuffer: 把 _CameraDepthTexture 显式绑到 Depth 这张 attachment, 再用 DepthVis
        //     把深度编码成颜色 Blit 进自己的 RT。渲染结束后读回像素。
        //   v1.43 那版是"cam.targetTexture=RT; cam.Render()"之后再 Blit, 那时 _CameraDepthTexture
        //   已经解绑, 读到的是一张常数图(日志里四个点全是 13.659), 所以无效; 这次是插进管线内部。
        static Texture2D ReadDepthCam(Camera cam, Material mat)
        {
            int W = Mathf.Clamp(Screen.width / 3, 64, 480);
            int H = Mathf.Clamp(Mathf.RoundToInt(W * (float)Screen.height / Mathf.Max(1, Screen.width)), 64, 540);
            RenderTexture rt = null;
            CommandBuffer cb = null;
            try
            {
                rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32);
                cb = new CommandBuffer { name = "PortDepthRead" };
                cb.SetGlobalTexture("_CameraDepthTexture", new RenderTargetIdentifier(BuiltinRenderTextureType.Depth));
                cb.Blit(BuiltinRenderTextureType.CurrentActive, new RenderTargetIdentifier(rt), mat);
                cam.AddCommandBuffer(CameraEvent.AfterEverything, cb);
                cam.Render();
                cam.RemoveCommandBuffer(CameraEvent.AfterEverything, cb);
                cb.Release();

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0f, 0f, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                return tex;
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "深度 读回异常 " + e.GetType().Name + ":" + e.Message);
                return null;
            }
            finally
            {
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        IEnumerator LightDepth(Camera cam, List<Renderer> rds)
        {
            var sh = Resources.Load<Shader>("DepthVis");
            if (sh == null) sh = Shader.Find("Port/DepthVis");
            if (sh == null) { PortLog.Write(Tag + "深度 找不到 shader DepthVis"); yield break; }

            var front = rds[rds.Count - 1];
            var baseRd = rds[0];
            float x0 = baseRd.bounds.center.x, y0 = baseRd.bounds.max.y + 0.002f;
            float top = rds[0].bounds.max.z;
            Vector3[] pts = {
                new Vector3(x0, y0, top + 0.10f), new Vector3(x0, y0, top + 0.06f),
                new Vector3(x0, y0, top - 0.02f), new Vector3(x0, y0, top - 0.10f),
                new Vector3(x0, y0, top - 0.22f)
            };
            string[] names = { "沿上0.10", "沿上0.06", "沿内0.02", "沿内0.10", "沿内0.22" };

            var prevMode = cam.depthTextureMode;
            Material mat = null;
            Texture2D tex = null;
            try
            {
                cam.depthTextureMode |= DepthTextureMode.Depth;
                mat = new Material(sh);
                tex = ReadDepthCam(cam, mat);
            }
            finally { cam.depthTextureMode = prevMode; }

            if (tex == null) { if (mat != null) UnityEngine.Object.Destroy(mat); yield break; }
            try
            {
                PortLog.Write(Tag + "深度 轻量读取 基卡上沿z=" + top.ToString("F3") + " 前卡上沿z="
                    + front.bounds.max.z.ToString("F3") + " 基卡顶y=" + baseRd.bounds.max.y.ToString("F3")
                    + " 前卡顶y=" + front.bounds.max.y.ToString("F3") + " 层数=" + rds.Count);
                Vector3 camPos = cam.transform.position;

                // v1.46: 先把"地板到底在哪一层高度"报出来 —— 草地板是 Custom/FloorShader 的大面,
                //   如果它比卡面还高, 下层卡就是被它整块盖掉(现象: 只剩最前面那张有纸面)。
                try
                {
                    var wm2 = WorldManager.instance;
                    if (wm2 != null)
                    {
                        var board = wm2.CurrentBoard;
                        if (board != null)
                        {
                            PortLog.Write(Tag + "深度 板=" + board.name + " pos=" + board.transform.position.ToString("F3")
                                + " scale=" + board.transform.lossyScale.ToString("F3"));
                            foreach (var r in board.GetComponentsInChildren<Renderer>(true))
                            {
                                if (r == null || !r.enabled) continue;
                                var shn = r.sharedMaterial != null && r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "?";
                                if (!shn.Contains("FloorShader")) continue;
                                var b2 = r.bounds;
                                PortLog.Write(Tag + "深度 地板 " + r.name + " sh=" + shn
                                    + " y=" + b2.min.y.ToString("F3") + "~" + b2.max.y.ToString("F3")
                                    + " bounds=" + b2.size.ToString("F2") + " center=" + b2.center.ToString("F2"));
                            }
                        }
                    }
                }
                catch (Exception e) { PortLog.Write(Tag + "深度 地板查询异常 " + e.GetType().Name); }

                // 同一条射线做一次物理查询: 谁在最近处(有碰撞体的), 名字+距离直接点名遮挡者
                try
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var vp0 = cam.WorldToViewportPoint(pts[i]);
                        var ray = cam.ViewportPointToRay(new Vector3(vp0.x, vp0.y, 0f));
                        var hits = Physics.RaycastAll(ray, 100f);
                        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                        var sb = new System.Text.StringBuilder();
                        sb.Append(Tag).Append("深度 射线 ").Append(names[i]).Append(" 命中=").Append(hits.Length);
                        int kk = 0;
                        foreach (var h in hits)
                        {
                            if (kk++ >= 4) break;
                            sb.Append(" | ").Append(h.collider.name)
                              .Append(" d=").Append(h.distance.ToString("F3"))
                              .Append(" y=").Append(h.point.y.ToString("F3"));
                        }
                        PortLog.Write(sb.ToString());
                    }
                }
                catch (Exception e) { PortLog.Write(Tag + "深度 射线异常 " + e.GetType().Name); }

                for (int i = 0; i < pts.Length; i++)
                {
                    var vp = cam.WorldToViewportPoint(pts[i]);
                    int px = Mathf.Clamp(Mathf.RoundToInt(vp.x * tex.width), 0, tex.width - 1);
                    int py = Mathf.Clamp(Mathf.RoundToInt(vp.y * tex.height), 0, tex.height - 1);
                    var c = tex.GetPixel(px, py);
                    float rawD = DecodeEye(c);
                    float eyePt = EyeOf(pts[i], cam);
                    // 三层平面各自的解析眼深(沿同一条射线): 基卡顶面 / 前卡顶面 / 地面 y=0
                    float eyeBase = PlnDepth(cam, pts[i], baseRd.bounds.max.y);
                    float eyeFront = PlnDepth(cam, pts[i], front.bounds.max.y);
                    float eyeFloor = PlnDepth(cam, pts[i], 0f);
                    PortLog.Write(Tag + "深度 " + names[i] + " px=" + px + "," + py
                        + " 眼深=" + rawD.ToString("F3")
                        + " | 该点=" + eyePt.ToString("F3")
                        + " 基卡面=" + eyeBase.ToString("F3")
                        + " 前卡面=" + eyeFront.ToString("F3")
                        + " 地面=" + eyeFloor.ToString("F3")
                        + " | d基=" + (rawD - eyeBase).ToString("F3")
                        + " d前=" + (rawD - eyeFront).ToString("F3")
                        + " d地=" + (rawD - eyeFloor).ToString("F3"));
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(tex);
                if (mat != null) UnityEngine.Object.Destroy(mat);
            }
        }

        // 沿相机射线打到 y=const 平面的交点的眼深; 打不到返回 -1
        static float PlnDepth(Camera cam, Vector3 target, float planeY)
        {
            Vector3 camPos = cam.transform.position;
            Vector3 dir = (target - camPos);
            if (Mathf.Abs(dir.y) < 1e-6f) return -1f;
            float t = (planeY - camPos.y) / dir.y;
            if (t <= 0f) return -1f;
            return EyeOf(camPos + dir * t, cam);
        }

        static Color Pick(Texture2D tex, Camera cam, Vector3 world)
        {
            if (tex == null || cam == null) return Color.black;
            var vp = cam.WorldToViewportPoint(world);
            if (vp.z <= 0f) return Color.black;
            int x = Mathf.Clamp(Mathf.RoundToInt(vp.x * tex.width), 0, tex.width - 1);
            int y = Mathf.Clamp(Mathf.RoundToInt(vp.y * tex.height), 0, tex.height - 1);
            return tex.GetPixel(x, y);
        }

        static int Delta(Color p, Color q)
        {
            return Mathf.Abs(Mathf.RoundToInt((p.r - q.r) * 255f)) +
                   Mathf.Abs(Mathf.RoundToInt((p.g - q.g) * 255f)) +
                   Mathf.Abs(Mathf.RoundToInt((p.b - q.b) * 255f));
        }

        static string PathOf(Renderer r)
        {
            if (r == null) return "?";
            Transform t = r.transform;
            string s = t.name + "/" + r.GetType().Name;
            for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }

        // v1.40: v1.38 的剖面把结论逼到一个死角 ——
        //   前卡 Card/MeshRenderer 的 bounds 上沿只有 0.567, 而"关掉前卡"能让 0.567~0.687 的
        //   下层条带复活; 说明前卡必定在别处还写过深度(只有深度、没有颜色)。
        //   颜色 pass 的几何不可能超出 bounds, 所以这条"只写深度"的绘制只可能来自:
        //     a) ShadowCaster pass(顶点用 UnityClipSpaceShadowCasterPos 沿法线偏移, 几何被推大);
        //     b) 相机实际走 Deferred, 物体的 DEFERRED pass 只写深度 + 零 albedo(我们 return 0);
        //     c) 全局阴影开关的连带行为。
        //   分四次抓帧: 基线 / 只关前卡投影 / 全局关阴影 / 强制 Forward。哪次让条带从草地变纸面, 就是它。
        IEnumerator ShadowProbe(Camera cam, Renderer front, Renderer baseRd)
        {
            string err = null;
            float x0 = baseRd.bounds.center.x, y0 = baseRd.bounds.max.y + 0.002f;
            float top = front.bounds.max.z;
            Vector3[] pts = {
                new Vector3(x0, y0, top + 0.10f),
                new Vector3(x0, y0, top + 0.06f),
                new Vector3(x0, y0, top + 0.02f),
                new Vector3(x0, y0, top - 0.02f)
            };
            var mr = front as MeshRenderer;
            PortLog.Write(Tag + "阴影 环境 renderingPath=" + cam.renderingPath + " actual=" + cam.actualRenderingPath
                + " depthTexMode=" + cam.depthTextureMode + " Quality.shadows=" + QualitySettings.shadows
                + " dist=" + QualitySettings.shadowDistance + " cascades=" + QualitySettings.shadowCascades
                + " front.shadowCasting=" + (mr != null ? mr.shadowCastingMode.ToString() : "null")
                + " front.receiveShadows=" + (mr != null ? mr.receiveShadows.ToString() : "null"));

            Texture2D tex = GrabFrame(cam, out err);
            if (tex == null) { PortLog.Write(Tag + "阴影 基线取帧失败 " + err); yield break; }
            try
            {
                PortLog.Write(Tag + "阴影 基线 抓帧完毕");
                for (int q = 0; q < pts.Length; q++) SampleAt(tex, cam, pts[q], "阴影 基线 z=" + pts[q].z.ToString("F3"));
            }
            finally { UnityEngine.Object.Destroy(tex); }

            if (mr != null)
            {
                var sm = mr.shadowCastingMode;
                tex = null;
                try { mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; tex = GrabFrame(cam, out err); }
                finally { mr.shadowCastingMode = sm; }
                if (tex == null) PortLog.Write(Tag + "阴影 关前卡投影 取帧失败 " + err);
                else
                {
                    try
                    {
                        PortLog.Write(Tag + "阴影 关前卡投影 抓帧完毕");
                        for (int q = 0; q < pts.Length; q++) SampleAt(tex, cam, pts[q], "阴影 关前卡投影 z=" + pts[q].z.ToString("F3"));
                    }
                    finally { UnityEngine.Object.Destroy(tex); }
                }
            }

            {
                var qs = QualitySettings.shadows;
                tex = null;
                try { QualitySettings.shadows = ShadowQuality.Disable; tex = GrabFrame(cam, out err); }
                finally { QualitySettings.shadows = qs; }
                if (tex == null) PortLog.Write(Tag + "阴影 全局关 取帧失败 " + err);
                else
                {
                    try
                    {
                        PortLog.Write(Tag + "阴影 全局关 抓帧完毕");
                        for (int q = 0; q < pts.Length; q++) SampleAt(tex, cam, pts[q], "阴影 全局关 z=" + pts[q].z.ToString("F3"));
                    }
                    finally { UnityEngine.Object.Destroy(tex); }
                }
            }

            {
                var rp = cam.renderingPath;
                tex = null;
                try { cam.renderingPath = RenderingPath.Forward; tex = GrabFrame(cam, out err); }
                finally { cam.renderingPath = rp; }
                if (tex == null) PortLog.Write(Tag + "阴影 强制Forward 取帧失败 " + err);
                else
                {
                    try
                    {
                        PortLog.Write(Tag + "阴影 强制Forward 抓帧完毕 actual=" + cam.actualRenderingPath);
                        for (int q = 0; q < pts.Length; q++) SampleAt(tex, cam, pts[q], "阴影 强制Forward z=" + pts[q].z.ToString("F3"));
                    }
                    finally { UnityEngine.Object.Destroy(tex); }
                }
            }
            PortLog.Write(Tag + "阴影 结束");
        }

        // v1.39 槽位级取证: 前卡三个槽位逐个换成洋红不透明, 看在"卡上沿之上"有没有洋红。
        //   有 → 该槽位画出的几何比 renderer.bounds 大(所以能盖住下层条带);
        //   没有 → 该槽位只在本卡范围内, 可排除。
        IEnumerator SlotProbe(Camera cam, Renderer front, Renderer baseRd)
        {
            string err = null;
            float x0 = baseRd.bounds.center.x, y0 = baseRd.bounds.max.y + 0.002f;
            float top = front.bounds.max.z;
            Vector3[] pts = {
                new Vector3(x0, y0, top + 0.06f),
                new Vector3(x0, y0, top + 0.02f),
                new Vector3(x0, y0, top - 0.02f),
                new Vector3(x0, y0, top - 0.10f),
                new Vector3(x0, y0, top - 0.22f)
            };
            var orig = front.sharedMaterials;
            var mf = front.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var mb = mf.sharedMesh.bounds;
                PortLog.Write(Tag + "槽探 前卡 mesh=" + mf.sharedMesh.name + " 局部c=" + mb.center.ToString("F3")
                    + " 局部s=" + mb.size.ToString("F3") + " scale=" + front.transform.lossyScale.ToString("F3")
                    + " renderer.bounds z=" + front.bounds.min.z.ToString("F3") + "~" + front.bounds.max.z.ToString("F3")
                    + " y=" + front.bounds.max.y.ToString("F3"));
            }
            PortLog.Write(Tag + "槽探 前卡 slots=" + orig.Length + " 上沿z=" + top.ToString("F3"));
            var mag = MakeMagenta();
            var clearSh = Shader.Find("Sprites/Default");
            Material clear = clearSh != null ? new Material(clearSh) : null;
            if (clear == null) { PortLog.Write(Tag + "槽探 缺 Sprites/Default 透明材质, 跳过"); yield break; }
            clear.SetColor("_Color", new Color(0f, 0f, 0f, 0f));
            for (int k = 0; k < orig.Length; k++)
            {
                var arr = (Material[])orig.Clone();
                for (int i = 0; i < arr.Length; i++) arr[i] = (i == k) ? mag : clear;
                Texture2D tex = null;
                try { front.sharedMaterials = arr; tex = GrabFrame(cam, out err); }
                finally { front.sharedMaterials = orig; }
                if (tex == null) { PortLog.Write(Tag + "槽探 slot" + k + " 取帧失败 " + err); continue; }
                try
                {
                    for (int q = 0; q < pts.Length; q++)
                        SampleAt(tex, cam, pts[q], "槽探 slot" + k + " z=" + pts[q].z.ToString("F3"));
                }
                finally { UnityEngine.Object.Destroy(tex); }
                yield return null;
            }
            if (mag != null) UnityEngine.Object.Destroy(mag);
            if (clear != null) UnityEngine.Object.Destroy(clear);
            PortLog.Write(Tag + "槽探 结束");
        }

        IEnumerator Peel(Camera cam, Renderer front, Renderer baseRd)
        {
            string err = null;
            float x0 = baseRd.bounds.center.x, y0 = baseRd.bounds.max.y + 0.002f;
            float top = baseRd.bounds.max.z;
            Vector3[] pts = {
                new Vector3(x0, y0, top - 0.13f),
                new Vector3(x0, y0, top - 0.20f),
                new Vector3(x0, y0, top - 0.25f)
            };
            var tex = GrabFrame(cam, out err);
            if (tex == null) { PortLog.Write(Tag + "剥离 基线取帧失败 " + err); yield break; }
            try
            {
                PortLog.Write(Tag + "剥离 基线");
                for (int q = 0; q < pts.Length; q++)
                    SampleAt(tex, cam, pts[q], "剥离 基线 z=" + pts[q].z.ToString("F3"));
            }
            finally { UnityEngine.Object.Destroy(tex); }

            var list = front.GetComponentsInChildren<Renderer>(true);
            PortLog.Write(Tag + "剥离 子树 renderer 数=" + list.Length);
            for (int k = 0; k < list.Length; k++)
            {
                var r = list[k];
                if (!r.enabled) { PortLog.Write(Tag + "剥离 #" + k + " " + NameOf(r) + " 已禁用 跳过"); continue; }
                if (r == front) { PortLog.Write(Tag + "剥离 #" + k + " " + NameOf(r) + " = 前卡本体 跳过(已单独测)"); continue; }
                r.enabled = false;
                var t2 = GrabFrame(cam, out err);
                r.enabled = true;
                if (t2 == null) { PortLog.Write(Tag + "剥离 #" + k + " 取帧失败 " + err); continue; }
                try
                {
                    for (int q = 0; q < pts.Length; q++)
                        SampleAt(t2, cam, pts[q], "剥离 #" + k + " " + NameOf(r) + " z=" + pts[q].z.ToString("F3"));
                }
                finally { UnityEngine.Object.Destroy(t2); }
                yield return null;
            }
            PortLog.Write(Tag + "剥离 结束");
        }

        static string NameOf(Renderer r)
        {
            return r.gameObject.name + "/" + r.GetType().Name + " slots=" + r.sharedMaterials.Length;
        }

        // v1.45: 取帧改成在相机自己的渲染管线里插 CommandBuffer 拷色 —— 不再改 cam.targetTexture,
        //   不再额外把整帧渲进 RenderTexture(MSAA8+HDR+Vulkan 下那套会把渲染状态搞脏/掉帧)。
        static Texture2D GrabFrame(Camera cam, out string err)
        {
            err = null;
            int W = Mathf.Clamp(Screen.width / 2, 64, 640);
            int H = Mathf.Clamp(Mathf.RoundToInt(W * (float)Screen.height / Mathf.Max(1, Screen.width)), 64, 720);
            RenderTexture rt = null;
            CommandBuffer cb = null;
            try
            {
                rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32);
                cb = new CommandBuffer { name = "PortGrab" };
                cb.Blit(BuiltinRenderTextureType.CurrentActive, new RenderTargetIdentifier(rt));
                cam.AddCommandBuffer(CameraEvent.AfterEverything, cb);
                cam.Render();
                cam.RemoveCommandBuffer(CameraEvent.AfterEverything, cb);
                cb.Release();

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0f, 0f, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                return tex;
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "取帧异常 " + e.GetType().Name + ":" + e.Message);
                return null;
            }
            finally
            {
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        static void SampleAt(Texture2D tex, Camera cam, Vector3 world, string label)
        {
            if (tex == null) return;
            var vp = cam.WorldToViewportPoint(world);
            if (vp.z <= 0f) { PortLog.Write(Tag + "PIX " + label + " 在相机背后"); return; }
            int x = Mathf.Clamp(Mathf.RoundToInt(vp.x * tex.width), 0, tex.width - 1);
            int y = Mathf.Clamp(Mathf.RoundToInt(vp.y * tex.height), 0, tex.height - 1);
            var col = tex.GetPixel(x, y);
            PortLog.Write(Tag + "PIX " + label + " px=" + x + "," + y
                + " rgb=" + Mathf.RoundToInt(col.r * 255f) + "," + Mathf.RoundToInt(col.g * 255f) + "," + Mathf.RoundToInt(col.b * 255f)
                + " a=" + col.a.ToString("F2"));
        }

        // 卡是平躺的(y 法线, z 是卡面"向上"), 叠卡时下层卡露在最前卡上沿外面的那条带子
        static Vector3 BandPoint(Renderer mr, float insetFromTop)
        {
            var b = mr.bounds;
            return new Vector3(b.center.x, b.max.y + 0.002f, b.max.z - insetFromTop);
        }


        static string FmtV3(Vector3 v) { return v.x.ToString("F2") + "," + v.y.ToString("F3") + "," + v.z.ToString("F2"); }
        static string FmtColor(Color c) { return (Mathf.RoundToInt(c.r * 255f)) + "," + (Mathf.RoundToInt(c.g * 255f)) + "," + (Mathf.RoundToInt(c.b * 255f)); }
        static string FmtVec(Vector4 v) { return v.x.ToString("F2") + "," + v.y.ToString("F2") + "," + v.z.ToString("F2") + "," + v.w.ToString("F2"); }
        static string TexName(MaterialPropertyBlock pb, string prop)
        {
            var t = pb.GetTexture(prop);
            return t == null ? "null" : t.name + "(" + t.width + "x" + t.height + ")";
        }

        IEnumerator ABTest(GameCard root)
        {
            if (_abBusy) yield break;
            _abBusy = true;
            try
            {
                var mats = new List<Material>();
                var rds = new List<Renderer>();
                var c = root;
                int idx = 0;
                while (c != null && idx < 6)
                {
                    var mr = c.CardRenderer;
                    if (mr != null && mr.sharedMaterials != null && mr.sharedMaterials.Length >= 3)
                    {
                        mats.Add(mr.sharedMaterials[2]);
                        rds.Add(mr);
                    }
                    c = c.Child; idx++;
                }
                if (rds.Count < 2) yield break;
                var cam = Camera.main;
                if (cam == null) yield break;

                // 取样点必须在 renderer 还开着的时候算好: enabled=false 的 Renderer 取 bounds 会抛 NullReference
                var bandPts = new List<Vector3>();
                for (int i = 0; i < rds.Count; i++) bandPts.Add(BandPoint(rds[i], 0.045f));
                var facePt = BandPoint(rds[rds.Count - 1], rds[rds.Count - 1].bounds.size.z * 0.5f - 0.02f);

                string err;
                var tex = GrabFrame(cam, out err);
                if (err != null) PortLog.Write(Tag + "PIX 取帧失败 " + err);
                if (tex != null)
                {
                    PortLog.Write(Tag + "PIX 基线 " + tex.width + "x" + tex.height + " 链上 " + rds.Count + " 张");
                    for (int i = 0; i < rds.Count; i++)
                        SampleAt(tex, cam, bandPts[i], "基线 卡" + i + " 条带");
                    SampleAt(tex, cam, facePt, "基线 最前卡 面心");
                    UnityEngine.Object.Destroy(tex);
                }

                var mag = MakeMagenta();
                for (int i = 0; i < rds.Count; i++)
                {
                    var arr = rds[i].sharedMaterials;
                    arr[2] = mag;
                    rds[i].sharedMaterials = arr;
                }
                PortLog.Write(Tag + "A/B 测试A 已把 " + rds.Count + " 张卡的卡面换成洋红 2s");
                yield return new WaitForSecondsRealtime(0.5f);
                tex = GrabFrame(cam, out err);
                if (tex != null)
                {
                    for (int i = 0; i < rds.Count; i++)
                        SampleAt(tex, cam, bandPts[i], "洋红 卡" + i + " 条带");
                    UnityEngine.Object.Destroy(tex);
                }
                else PortLog.Write(Tag + "PIX 洋红阶段取帧失败 " + err);
                yield return new WaitForSecondsRealtime(1.5f);
                for (int i = 0; i < rds.Count; i++)
                {
                    var arr = rds[i].sharedMaterials;
                    arr[2] = mats[i];
                    rds[i].sharedMaterials = arr;
                }
                PortLog.Write(Tag + "A/B 测试A 已还原");

                yield return new WaitForSecondsRealtime(1.0f);
                // 最前面那张(Child==null)的卡面临时关掉
                var last = root;
                while (last.Child != null) last = last.Child;
                var lastMr = last.CardRenderer;
                if (lastMr != null)
                {
                    lastMr.enabled = false;
                    PortLog.Write(Tag + "A/B 测试B 已临时关掉最前卡卡面 2s (" + (last.CardData != null ? last.CardData.Name : last.name) + ")");
                    yield return new WaitForSecondsRealtime(0.5f);
                    tex = GrabFrame(cam, out err);
                    if (tex != null)
                    {
                        for (int i = 0; i < rds.Count - 1; i++)
                            SampleAt(tex, cam, bandPts[i], "关前卡 卡" + i + " 条带");
                        UnityEngine.Object.Destroy(tex);
                    }
                    yield return new WaitForSecondsRealtime(1.5f);
                    lastMr.enabled = true;
                    PortLog.Write(Tag + "A/B 测试B 已还原");
                }

                // C: 把下层卡整体抬高 0.6 —— 抬高后纸面出现 ⇒ 是被最前卡遮挡(深度/覆盖);
                //    仍然只有名字没有纸面 ⇒ 这些 renderer 根本没出像素(材质属性/剔除)。
                yield return new WaitForSecondsRealtime(0.8f);
                var liftedT = new List<Transform>();
                var liftedP = new List<Vector3>();
                var cc = root;
                int kk = 0;
                while (cc != null && cc.Child != null && kk < 6) { liftedT.Add(cc.transform); liftedP.Add(cc.transform.position); cc = cc.Child; kk++; }
                if (liftedT.Count > 0 && liftedT.Count <= rds.Count)
                {
                    for (int i = 0; i < liftedT.Count; i++) liftedT[i].position = liftedP[i] + Vector3.up * 0.6f;
                    PortLog.Write(Tag + "A/B 测试C 已把 " + liftedT.Count + " 张下层卡抬高 0.6");
                    yield return new WaitForSecondsRealtime(0.4f);
                    tex = GrabFrame(cam, out err);
                    if (tex != null)
                    {
                        for (int i = 0; i < liftedT.Count; i++)
                            SampleAt(tex, cam, BandPoint(rds[i], 0.045f), "抬高 卡" + i + " 条带");
                        UnityEngine.Object.Destroy(tex);
                    }
                    else PortLog.Write(Tag + "PIX 抬高阶段取帧失败 " + err);
                    for (int i = 0; i < liftedT.Count; i++) if (liftedT[i] != null) liftedT[i].position = liftedP[i];
                    PortLog.Write(Tag + "A/B 测试C 已还原");
                }
            }
            finally { StartCoroutine(ClearBusy()); }
        }

        IEnumerator ClearBusy()
        {
            yield return new WaitForSecondsRealtime(1.0f);
            _abBusy = false;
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
