using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace StacklandsPort
{
    /// <summary>
    /// v1.34 卡包封面取证。
    /// 症状: 场内的「一个新世界」卡包底色 = (52,52,68) 深藏青(对), 但卡包行(卖货行/???行)里的卡包
    ///   底色是 (0,0,0) 纯黑, 另一帧是 (0,57,56) 暗青绿 —— 同一套 BoosterShader 却两种结果,
    ///   说明行内卡包的 _Color/_Color2/_IconTex/_HasIcon 或 renderQueue 与场内那只不同。
    /// 这里把每一个用 Booster 系 shader 的 renderer 连同材质真值、属性块真值全打出来逐只对比。
    /// </summary>
    public class PortBoosterProbe : MonoBehaviour
    {
        const string Tag = "[BoosterProbe]";
        bool _done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            try
            {
                var go = new GameObject("PortBoosterProbe");
                DontDestroyOnLoad(go);
                go.AddComponent<PortBoosterProbe>();
            }
            catch { }
        }

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(8f);
            yield return Dump("8s");
            yield return new WaitForSecondsRealtime(32f);
            yield return Dump("40s");
            _done = true;
        }

        IEnumerator Dump(string when)
        {
            int n = 0;
            Camera cam = Camera.main;
            Texture2D tex = null;
            if (cam != null) tex = Grab(cam);
            MeshRenderer[] all = null;
            try { all = FindObjectsOfType<MeshRenderer>(true); } catch { }
            if (all == null) yield break;
            for (int i = 0; i < all.Length; i++)
            {
                var mr = all[i];
                if (mr == null) continue;
                Material[] mats = null;
                try { mats = mr.sharedMaterials; } catch { }
                if (mats == null || mats.Length == 0) continue;
                RecordShader(mats);
                bool isBooster = false;
                // v1.35: 只按 shader 名判定会漏(真机上一次都命中 0 个)。这里把 GO 名/父名/材质名
                //   也纳入: 卡包行那排对象在运行期可能被换成别的材质, 材质名仍然带 Booster。
                string gn = mr.gameObject.name ?? "";
                string pn = mr.transform.parent != null ? (mr.transform.parent.name ?? "") : "";
                if (gn.IndexOf("ooster", StringComparison.OrdinalIgnoreCase) >= 0
                    || pn.IndexOf("ooster", StringComparison.OrdinalIgnoreCase) >= 0
                    || gn.IndexOf("Boo", StringComparison.OrdinalIgnoreCase) >= 0) isBooster = true;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mm = mats[m];
                    var sh = mm != null ? mm.shader : null;
                    if (sh != null && sh.name != null && sh.name.IndexOf("ooster", StringComparison.OrdinalIgnoreCase) >= 0) isBooster = true;
                    if (mm != null && mm.name != null && mm.name.IndexOf("ooster", StringComparison.OrdinalIgnoreCase) >= 0) isBooster = true;
                }
                if (!isBooster) continue;
                n++;
                if (n > 24) break;

                var sb = new StringBuilder();
                sb.Append(Tag).Append(" ").Append(when).Append(" #").Append(n)
                    .Append(" go=").Append(mr.gameObject.name)
                    .Append(" parent=").Append(mr.transform.parent != null ? mr.transform.parent.name : "null")
                    .Append(" pos=").Append(FmtV3(mr.transform.position))
                    .Append(" en=").Append(mr.enabled)
                    .Append(" vis=").Append(mr.isVisible)
                    .Append(" q=").Append(mr.material != null ? mr.material.renderQueue : -1)
                    .Append(" bounds=").Append(FmtV3(mr.bounds.center)).Append("/").Append(FmtV3(mr.bounds.size));
                for (int m = 0; m < mats.Length; m++)
                    sb.Append(" | m").Append(m).Append("=").Append(mats[m] != null && mats[m].shader != null ? mats[m].shader.name : "null");
                PortLog.Write(sb.ToString());

                var pb = new MaterialPropertyBlock();
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null) continue;
                    var line = new StringBuilder();
                    line.Append(Tag).Append("    m").Append(m)
                        .Append(" mat=").Append(mats[m].name)
                        .Append(" matColor=").Append(mats[m].HasProperty("_Color") ? FmtC(mats[m].GetColor("_Color")) : "-")
                        .Append(" matColor2=").Append(mats[m].HasProperty("_Color2") ? FmtC(mats[m].GetColor("_Color2")) : "-")
                        .Append(" matIcon=").Append(TexOf(mats[m], "_IconTex"))
                        .Append(" matMain=").Append(TexOf(mats[m], "_MainTex"))
                        .Append(" matRainbow=").Append(TexOf(mats[m], "_RainbowTex"));
                    try { mr.GetPropertyBlock(pb, m); } catch { continue; }
                    line.Append(" | PB _Color=").Append(pb.GetColor("_Color"))
                        .Append(" _Color2=").Append(pb.GetColor("_Color2"))
                        .Append(" _IconColor=").Append(pb.GetColor("_IconColor"))
                        .Append(" _HasIcon=").Append(pb.GetFloat("_HasIcon").ToString("F2"))
                        .Append(" _IconUV=").Append(pb.GetVector("_IconUV").ToString("F3"))
                        .Append(" icon=").Append(TexOf(pb, "_IconTex"))
                        .Append(" rainbow=").Append(TexOf(pb, "_RainbowTex"));
                    PortLog.Write(line.ToString());
                }
                if (tex != null)
                {
                    var vp = cam.WorldToViewportPoint(mr.bounds.center);
                    if (vp.z > 0f)
                    {
                        int x = Mathf.Clamp(Mathf.RoundToInt(vp.x * tex.width), 0, tex.width - 1);
                        int y = Mathf.Clamp(Mathf.RoundToInt(vp.y * tex.height), 0, tex.height - 1);
                        var col = tex.GetPixel(x, y);
                        PortLog.Write(Tag + "    面心 px=" + x + "," + y + " rgb="
                            + Mathf.RoundToInt(col.r * 255f) + "," + Mathf.RoundToInt(col.g * 255f) + "," + Mathf.RoundToInt(col.b * 255f));
                    }
                }
            }
            if (tex != null) Destroy(tex);
            PortLog.Write(Tag + " " + when + " 共 " + n + " 个 Booster renderer");
            PortLog.Write(Tag + " " + when + " 场景里出现过的 shader: " + _shaders.Count + " 种"
                + (n == 0 ? " | " + string.Join(" / ", _shaders.ToArray()) : ""));
            yield return null;
        }

        readonly List<string> _shaders = new List<string>();
        void RecordShader(Material[] mats)
        {
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] == null || mats[m].shader == null) continue;
                string nm = mats[m].shader.name;
                if (nm != null && !_shaders.Contains(nm)) _shaders.Add(nm);
            }
        }

        static Texture2D Grab(Camera cam)
        {
            RenderTexture rt = null;
            try
            {
                int W = Mathf.Clamp(Screen.width / 2, 64, 640);
                int H = Mathf.Clamp(Mathf.RoundToInt(W * (float)Screen.height / Mathf.Max(1, Screen.width)), 64, 720);
                rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
                var old = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = old;
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0f, 0f, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                return tex;
            }
            catch { return null; }
            finally { if (rt != null) RenderTexture.ReleaseTemporary(rt); }
        }

        static string FmtV3(Vector3 v) { return v.x.ToString("F2") + "," + v.y.ToString("F3") + "," + v.z.ToString("F2"); }
        static string FmtC(Color c) { return Mathf.RoundToInt(c.r * 255f) + "," + Mathf.RoundToInt(c.g * 255f) + "," + Mathf.RoundToInt(c.b * 255f) + " a" + c.a.ToString("F2"); }
        static string TexOf(Material m, string p)
        {
            try
            {
                if (m == null || !m.HasProperty(p)) return "-";
                var t = m.GetTexture(p);
                return t == null ? "null" : t.name + "(" + t.width + "x" + t.height + ")";
            }
            catch { return "err"; }
        }
        static string TexOf(MaterialPropertyBlock pb, string p)
        {
            try
            {
                var t = pb.GetTexture(p);
                return t == null ? "pb-null" : t.name + "(" + t.width + "x" + t.height + ")";
            }
            catch { return "err"; }
        }
    }
}
