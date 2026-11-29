// PortRenderAudit.cs — 渲染取证 (只读日志, 不改任何渲染状态)
//
// 目的: 用户反馈"没有原版味道/渲染问题", 但离线无法判断到底哪一层没生效。
// 这里把"实际在用的 shader/材质/后处理/相机参数/卡牌 sprite"打到 PortLog。
// v0.30: 1) 修 BoolParameter→bool 的强转异常; 2) 每段独立 try/catch, 一段失败不影响其余;
//        3) 分别在 6s(主菜单)和 25s(开局棋盘)各dump一次, 便于对比。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace StacklandsPort
{
    public static class PortRenderAudit
    {
        const string Tag = "[RenderAudit] ";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortRenderAudit]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        internal sealed class Runner : MonoBehaviour
        {
            IEnumerator Start()
            {
                yield return new WaitForSeconds(6f);
                Section("menu");
                yield return new WaitForSeconds(19f);
                // v0.38: 开局只跑卡面那 4 行(很轻), 全量 dump 仍按需开关
                try { DumpCardArt(); } catch (System.Exception e) { PortLog.Write(Tag + "cardart 失败: " + e.Message); }
                // v1.11: 板面上那几团"纯黑蓬松轮廓"来源不明, 每 10s 存一份板面渲染器快照(只打可疑项 + 全量摘要)
                for (int i = 0; i < 3; i++)
                {
                    Safe("board", DumpBoardBlobs);
                    yield return new WaitForSeconds(10f);
                }
                if (!System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "render_audit_full"))) yield break;
                Section("in-game");
            }
        }

        static void Section(string label)
        {
            try { PortLog.Write(Tag + "==== dump " + label + " ===="); } catch { }
            Safe("camera", DumpCamera);
            Safe("postfx", DumpPost);
            Safe("shaders", DumpShaders);
            Safe("sprites", DumpSprites);
            Safe("bad-materials", DumpBadMaterials);
            Safe("cardart", DumpCardArt);
        }

        static void Safe(string name, Action a)
        {
            try { a(); }
            catch (Exception e) { PortLog.Write(Tag + name + " 异常: " + e.GetType().Name + " " + e.Message); }
        }

        static void DumpCamera()
        {
            var cam = Camera.main;
            if (cam == null) { PortLog.Write(Tag + "没有 MainCamera"); return; }
            PortLog.Write(Tag + "camera clear=" + cam.clearFlags + " bg=" + cam.backgroundColor +
                          " ortho=" + cam.orthographic + " size=" + cam.orthographicSize +
                          " hdr=" + cam.allowHDR + " msaa=" + cam.allowMSAA +
                          " cullingMask=" + cam.cullingMask + " depth=" + cam.depth +
                          " fov=" + cam.fieldOfView.ToString("F2") +
                          " pos=" + cam.transform.position.ToString("F3") +
                          " rot=" + cam.transform.eulerAngles.ToString("F3") +
                          " near=" + cam.nearClipPlane.ToString("F3") + " far=" + cam.farClipPlane.ToString("F3"));
        }

        static void DumpPost()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var layer = cam.GetComponent("PostProcessLayer");
            if (layer == null) { PortLog.Write(Tag + "相机上没有 PostProcessLayer"); }
            else
            {
                var t = layer.GetType();
                var res = t.GetField("m_Resources", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                var resVal = res != null ? res.GetValue(layer) : null;
                PortLog.Write(Tag + "PostProcessLayer enabled=" + ((Behaviour)layer).enabled +
                              " resources=" + (resVal == null ? "null" : resVal.GetType().Name));
            }

            foreach (var mb in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
            {
                if (mb == null || mb.GetType().Name != "PostProcessVolume") continue;
                var t = mb.GetType();
                var profField = t.GetField("sharedProfile", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var profile = profField != null ? profField.GetValue(mb) : null;
                var isGlobal = t.GetField("isGlobal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var weight = t.GetField("weight", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                string profName = profile == null ? "null"
                    : (profile is UnityEngine.Object ? ((UnityEngine.Object)profile).name : profile.ToString());
                PortLog.Write(Tag + "volume " + mb.name + " global=" + (isGlobal != null ? isGlobal.GetValue(mb) : "?") +
                              " weight=" + (weight != null ? weight.GetValue(mb) : "?") + " profile=" + profName);
                if (profile == null) continue;
                var settingsField = profile.GetType().GetField("settings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var settings = settingsField != null ? settingsField.GetValue(profile) as IList : null;
                if (settings == null) { PortLog.Write(Tag + "  profile 读不到 settings"); continue; }
                var names = new List<string>();
                foreach (var s in settings)
                {
                    if (s == null) continue;
                    names.Add(s.GetType().Name + "=" + (ReadEnabled(s) ? "on" : "off"));
                }
                PortLog.Write(Tag + "  effects: " + string.Join(", ", names));
            }
        }

        /// <summary>PostProcessing 的参数是 ParameterOverride/BoolParameter 这类结构, enabled 不是裸 bool。</summary>
        static bool ReadEnabled(object setting)
        {
            var f = setting.GetType().GetField("enabled", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) return false;
            var v = f.GetValue(setting);
            if (v is bool b) return b;
            if (v == null) return false;
            var inner = v.GetType().GetField("value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                     ?? v.GetType().GetField("m_Value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (inner != null)
            {
                var iv = inner.GetValue(v);
                if (iv is bool ib) return ib;
            }
            return false;
        }

        static void DumpShaders()
        {
            var shaderCount = new Dictionary<string, int>();
            var renderers = UnityEngine.Object.FindObjectsOfType<Renderer>();
            int taken = 0;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    string key = m == null || m.shader == null ? "(null)" : m.shader.name;
                    shaderCount[key] = shaderCount.TryGetValue(key, out var c) ? c + 1 : 1;
                }
                if (++taken >= 4000) break;
            }
            var top = shaderCount.OrderByDescending(kv => kv.Value).Take(14).Select(kv => kv.Key + " x" + kv.Value);
            PortLog.Write(Tag + "renderers=" + renderers.Length + " shaders top: " + string.Join(" | ", top));

            // 卡牌精灵所在渲染器用的材质, 逐个列出前 6 个
            int listed = 0;
            foreach (var sr in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
            {
                if (sr == null) continue;
                var mat = sr.sharedMaterial;
                PortLog.Write(Tag + "sr " + sr.name + " mat=" + (mat == null ? "null" : mat.name) +
                              " shader=" + (mat == null || mat.shader == null ? "null" : mat.shader.name));
                if (++listed >= 6) break;
            }
        }

        static void DumpSprites()
        {
            var sample = new List<string>();
            foreach (var sr in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
            {
                if (sr == null || sr.sprite == null) continue;
                var tr = sr.transform;
                sample.Add($"{sr.name}: sprite={sr.sprite.name} tex={sr.sprite.texture?.name} rect={sr.sprite.rect} " +
                           $"pivot={sr.sprite.pivot} flipXY={sr.flipX}/{sr.flipY} scale={tr.lossyScale} rot={tr.eulerAngles.z:0.0}");
                if (sample.Count >= 10) break;
            }
            PortLog.Write(Tag + "sprite sample: " + string.Join(" || ", sample));
        }

        /// <summary>
        // v1.11: 板面渲染器快照 —— 抓"纯黑一团"的来源
        //   判定: 渲染器包围盒落在板面范围内, 且满足 (shader 为空 / 主贴图为空 / 材质颜色近黑 / 材质名带 Default|Checker)
        //   每行给: 名字|活跃|类型|shader|材质名|颜色|主贴图|世界坐标|包围盒尺寸|排序层
        static void DumpBoardBlobs()
        {
            var renderers = UnityEngine.Object.FindObjectsOfType<Renderer>();
            int hits = 0, total = 0;
            var names = new System.Text.StringBuilder();
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var b = r.bounds;
                if (b.center.x < -12f || b.center.x > 12f || b.center.z < -6f || b.center.z > 12f) continue;
                total++;
                var m = r.sharedMaterial;
                var sh = m != null ? m.shader : null;
                var texName = "null";
                Color col = Color.white;
                bool hasTex = false;
                string matName = "null";
                if (m != null)
                {
                    matName = m.name;
                    if (m.HasProperty("_Color")) col = m.GetColor("_Color");
                    if (m.HasProperty("_MainTex"))
                    {
                        var t = m.GetTexture("_MainTex");
                        hasTex = t != null;
                        texName = hasTex ? t.name : "null";
                    }
                }
                bool sus = sh == null || !hasTex || (col.r + col.g + col.b) < 0.15f
                           || matName.Contains("Default") || matName.Contains("Checker");
                if (names.Length < 900)
                    names.Append(r.name + "/" + (r.GetType() == typeof(SpriteRenderer) ? "SR" : "MR") + ",");
                if (!sus) continue;
                hits++;
                PortLog.Write(Tag + "board? " + r.name + " act=" + r.gameObject.activeInHierarchy +
                              " " + (r.GetType() == typeof(SpriteRenderer) ? "SR" : "MR") +
                              " shader=" + (sh == null ? "null" : sh.name) + " mat=" + matName +
                              " col=" + col.r.ToString("F2") + "," + col.g.ToString("F2") + "," + col.b.ToString("F2") +
                              " tex=" + texName +
                              " pos=" + b.center.x.ToString("F2") + "," + b.center.y.ToString("F2") + "," + b.center.z.ToString("F2") +
                              " size=" + b.size.x.ToString("F2") + "," + b.size.y.ToString("F2") + "," + b.size.z.ToString("F2") +
                              " order=" + (r is SpriteRenderer ? ((SpriteRenderer)r).sortingOrder.ToString() : "-"));
            }
            PortLog.Write(Tag + "board blobs hits=" + hits + "/" + total + " seen=[" + names + "]");
        }

        /// v0.37: 卡面美术层专查 —— 卡牌字(村民/岩石)是 TMP, 图案是 CardIcon 上的 SpriteRenderer,
        /// 图案倒立只可能来自 sprite 的 rect/pivot/flip 或精灵网格 UV, 与 Shapes 卡框无关。
        /// 这里直接打印 sprite.uv 前 4 个角与渲染器网格的 UV 范围, 一次日志就能定位。
        /// </summary>
        static void DumpCardArt()
        {
            int n = 0;
            foreach (var sr in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
            {
                if (sr == null || sr.sprite == null) continue;
                if (sr.gameObject.name != "CardIcon") continue;
                var sp = sr.sprite;
                var uv = sp.uv;
                var mesh = sr.GetComponent<MeshFilter>() != null ? sr.GetComponent<MeshFilter>().sharedMesh : null;
                string meshUv = "no-mesh";
                if (mesh != null)
                {
                    var uvs = mesh.uv;
                    if (uvs != null && uvs.Length > 0)
                    {
                        float minY = 9f, maxY = -9f, minX = 9f, maxX = -9f;
                        for (int i = 0; i < uvs.Length; i++)
                        {
                            minX = Mathf.Min(minX, uvs[i].x); maxX = Mathf.Max(maxX, uvs[i].x);
                            minY = Mathf.Min(minY, uvs[i].y); maxY = Mathf.Max(maxY, uvs[i].y);
                        }
                        meshUv = $"uv.x=[{minX:F3},{maxX:F3}] uv.y=[{minY:F3},{maxY:F3}] verts={uvs.Length}";
                    }
                }
                var tr = sr.transform;
                PortLog.Write(Tag + "cardart " + sr.name + " sprite=" + sp.name +
                              " tex=" + (sp.texture != null ? sp.texture.name : "null") +
                              " rect=" + sp.rect + " pivot=" + sp.pivot +
                              " texSize=" + (sp.texture != null ? sp.texture.width + "x" + sp.texture.height : "?") +
                              " uv=" + (uv != null ? string.Join(";", System.Array.ConvertAll(uv, v => v.ToString("F3"))) : "?") +
                              " flipXY=" + sr.flipX + "/" + sr.flipY +
                              " lossyScale=" + tr.lossyScale + " rotZ=" + tr.eulerAngles.z.ToString("F1") +
                              " meshUV=" + meshUv);
                if (++n >= 4) break;
            }
            PortLog.Write(Tag + "cardart sampled=" + n);
        }

        static void DumpBadMaterials()
        {
            int bad = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null) continue;
                if (m.shader == null) { PortLog.Write(Tag + "材质 shader=null: " + m.name); bad++; }
                else if (!m.shader.isSupported) { PortLog.Write(Tag + "shader 不被支持: " + m.shader.name + " (mat=" + m.name + ")"); bad++; }
                if (bad >= 30) break;
            }
            // v1.06: 空名材质的那个 Hidden/InternalErrorShader 找不到归属, 这里补一轮"渲染器→材质→shader"反查。
            int badR = 0;
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mm = mats[i];
                    if (mm == null) { PortLog.Write(Tag + "坏渲染器 " + Path(r.transform) + " 槽" + i + " mat=null"); badR++; break; }
                    if (mm.shader == null || !mm.shader.isSupported)
                    {
                        PortLog.Write(Tag + "坏渲染器 " + Path(r.transform) + " 槽" + i +
                                      " mat='" + mm.name + "' shader='" + (mm.shader != null ? mm.shader.name : "null") + "'");
                        badR++; break;
                    }
                }
                if (badR >= 20) break;
            }
            PortLog.Write(Tag + "bad materials=" + bad + " badRenderers=" + badR);
        }

        static string Path(Transform t)
        {
            string s = t.name;
            while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
