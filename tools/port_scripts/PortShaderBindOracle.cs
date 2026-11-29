// PortShaderBindOracle.cs — 绑定层 A/B 取证 (v1.11)
// 原版 DXBC 被剥掉了 RDEF 反射块, t#/cb# 没有名字; 端口靠"材质值 + 截图像素"反推登记槽位,
// 一旦登记错(如卡面 t0 绑成 _MainTex、地面 _m12 绑成 _EdgeColor) 画面就错位。
// 本工具只在 Application.persistentDataPath/probe_shaderbind.txt 存在时启动, 逐条:
//   1) 把目标属性覆写成标记值(颜色=洋红 / 贴图=纯红)
//   2) Camera.targetTexture 渲进 RT -> ReadPixels -> 16x9 网格均值
//   3) 与覆写前基线比, 打出 Δ 最大的格子 => "这个属性到底驱动屏幕上哪一块"
// 不碰 ScreenCapture(Vulkan 会崩)。
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace StacklandsPort
{
    public static class PortShaderBindOracle
    {
        const string Tag = "[BindOracle] ";
        static string CfgPath { get { return Path.Combine(Application.persistentDataPath, "probe_shaderbind.txt"); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            try { if (!File.Exists(CfgPath)) return; } catch { return; }
            var go = new GameObject("[PortShaderBindOracle]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        // 一批"关键绑定"清单: 每行 shader,属性,模式。auto 模式下逐条跑, 一次出整张表。
        static readonly string[][] AutoPlan = new string[][]
        {
            new[] { "Custom/FloorShader",        "_StoneColor", "color"   },  // 顶条带(卡包行底)
            new[] { "Custom/FloorShader",        "_StoneEdge",  "color"   },
            new[] { "Custom/FloorShader",        "_EdgeColor",  "color"   },  // 内圈环
            new[] { "Custom/FloorShader",        "_Color",      "color"   },  // 板外草地
            new[] { "Custom/FloorShader",        "_Color2",     "color"   },  // 板内主区
            new[] { "Custom/CardShaderTest",     "_IconTex",    "texture" },  // 卡面插画 t0
            new[] { "Custom/CardShaderTest",     "_SecondaryTex","texture"},
            new[] { "Custom/CardShaderTest",     "_IconColor",  "color"   },
            new[] { "Custom/CardShaderTest",     "_Color",      "color"   },
            new[] { "Custom/CardShaderTest",     "_Color2",     "color"   },
            new[] { "Custom/BoosterShader",      "_IconTex",    "texture" },  // 卡包封面插画
            new[] { "Custom/BoosterShader",      "_MainTex",    "texture" },  // 封面斜纹掩码
            new[] { "Custom/BoosterShaderTop",   "_IconTex",    "texture" },
        };

        internal sealed class Runner : MonoBehaviour
        {
            const int W = 320, H = 180, GX = 16, GY = 9;
            RenderTexture _rt;
            Texture2D _read;
            Texture2D _red;

            IEnumerator Start()
            {
                yield return new WaitForSecondsRealtime(1.0f);
                string[] lines;
                try { lines = File.ReadAllLines(CfgPath); } catch (Exception e) { PortLog.Write(Tag + "读配置失败 " + e.Message); yield break; }
                foreach (var raw in lines)
                {
                    if (raw == null) continue;
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    if (line == "auto")
                    {
                        foreach (var item in AutoPlan)
                        {
                            try { yield return Probe("shader=" + item[0] + ",prop=" + item[1] + ",mode=" + item[2]); }
                            catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
                            yield return new WaitForSecondsRealtime(0.3f);
                        }
                        continue;
                    }
                    try { yield return Probe(line); }
                    catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
                    yield return new WaitForSecondsRealtime(0.4f);
                }
                PortLog.Write(Tag + "完成");
            }

            IEnumerator Probe(string line)
            {
                string shader = null, prop = null, mode = "color";
                foreach (var seg in line.Split(','))
                {
                    int eq = seg.IndexOf('=');
                    if (eq < 0) continue;
                    string k = seg.Substring(0, eq).Trim(), v = seg.Substring(eq + 1).Trim();
                    if (k == "shader") shader = v; else if (k == "prop") prop = v; else if (k == "mode") mode = v;
                }
                if (prop == null) { PortLog.Write(Tag + "缺 prop: " + line); yield break; }

                var targets = new List<Material>();
                foreach (var mr in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
                {
                    if (mr == null || !mr.isVisible) continue;
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null || m.shader == null) continue;
                        if (shader != null && m.shader.name != shader) continue;
                        if (!m.HasProperty(prop)) continue;
                        if (!targets.Contains(m)) targets.Add(m);
                    }
                }
                PortLog.Write(Tag + "prop=" + prop + " shader=" + (shader ?? "*") + " 命中材质=" + targets.Count + " mode=" + mode);
                if (targets.Count == 0) yield break;

                Camera cam = Camera.main;
                if (cam == null) { PortLog.Write(Tag + "无 Camera.main"); yield break; }
                EnsureBuffers();

                Color[] before = Capture(cam);
                if (before == null) yield break;

                var savedColors = new Color[targets.Count];
                var savedTex = new Texture[targets.Count];
                if (mode == "texture") MakeRed();
                for (int i = 0; i < targets.Count; i++)
                {
                    var m = targets[i];
                    savedColors[i] = m.HasProperty(prop) ? m.GetColor(prop) : Color.black;
                    savedTex[i] = m.GetTexture(prop);
                    if (mode == "texture") m.SetTexture(prop, _red);
                    else m.SetColor(prop, new Color(1f, 0f, 1f, 1f));
                }

                yield return new WaitForEndOfFrame();
                Color[] after = Capture(cam);
                if (after == null)
                {
                    for (int i = 0; i < targets.Count; i++) Restore(targets[i], prop, savedColors[i], savedTex[i], mode);
                    yield break;
                }

                int changed = 0, bestCell = -1; float bestD = 0f;
                for (int i = 0; i < before.Length; i++)
                {
                    float d = Mathf.Abs(before[i].r - after[i].r) + Mathf.Abs(before[i].g - after[i].g) + Mathf.Abs(before[i].b - after[i].b);
                    if (d > 0.06f) changed++;
                    if (d > bestD) { bestD = d; bestCell = i; }
                }
                string where = bestCell >= 0 ? ("gx" + (bestCell % GX) + "gy" + (bestCell / GX) + " Δ/3=" + (bestD / 3f).ToString("F3")) : "-";
                PortLog.Write(Tag + "结果 " + prop + " 变化格=" + changed + "/" + before.Length + " 最大 " + where);
                for (int i = 0; i < targets.Count; i++) Restore(targets[i], prop, savedColors[i], savedTex[i], mode);
            }

            void Restore(Material m, string prop, Color c, Texture t, string mode)
            {
                if (mode == "texture") m.SetTexture(prop, t); else m.SetColor(prop, c);
            }

            void EnsureBuffers()
            {
                if (_rt == null)
                {
                    _rt = new RenderTexture(W, H, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    _rt.Create();
                }
                if (_read == null) _read = new Texture2D(W, H, TextureFormat.RGBA32, false);
            }

            void MakeRed()
            {
                if (_red != null) return;
                _red = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var px = new Color[16];
                for (int i = 0; i < 16; i++) px[i] = new Color(1f, 0f, 0f, 1f);
                _red.SetPixels(px); _red.Apply(false, false);
            }

            Color[] Capture(Camera cam)
            {
                var prevTarget = cam.targetTexture;
                var prevActive = RenderTexture.active;
                try
                {
                    cam.targetTexture = _rt;
                    cam.Render();
                    cam.targetTexture = prevTarget;
                    RenderTexture.active = _rt;
                    _read.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
                    _read.Apply(false, false);
                    var src = _read.GetPixels();
                    var cells = new Color[GX * GY];
                    int cw = W / GX, ch = H / GY;
                    for (int gy = 0; gy < GY; gy++)
                        for (int gx = 0; gx < GX; gx++)
                        {
                            Color sum = Color.black;
                            for (int y = 0; y < ch; y++)
                                for (int x = 0; x < cw; x++)
                                    sum += src[(gy * ch + y) * W + (gx * cw + x)];
                            cells[gy * GX + gx] = sum / (cw * ch);
                        }
                    return cells;
                }
                catch (Exception e) { PortLog.Write(Tag + "读回失败 " + e.GetType().Name + " " + e.Message); return null; }
                finally { cam.targetTexture = prevTarget; RenderTexture.active = prevActive; }
            }
        }
    }
}
