using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace StacklandsPort
{
    /// <summary>
    /// 真机可视诊断 HUD (v0.42)。
    /// 目的: 拿不到 adb / 不方便拖 files 日志时, 让屏幕自己把关键事实报出来, 并给两个可点的 A/B 开关:
    ///   [后处理 ON/OFF]  -> 校正整体亮度
    ///   [卡面 描边/原样] -> 校正卡面美术
    /// 想彻底关掉这块 HUD: 在 files 目录放一个空文件 hud_off。
    /// </summary>
    public static class PortDiag
    {
        public static bool PostFxOn;
        // v0.87: 默认不再画调试 HUD。之前那块 60% 宽、0.6 黑的 IMGUI 底板正好盖在卡场正中,
        // 真机上看就是"卡场上出现一大块黑色"; 需要时在 files 里放一个空文件 hud_on 再进游戏。
        static bool _hidden = true;
        static bool _userHid;
        static float _hideAt;
        static readonly List<string> _lines = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortDiag]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        static int CountEnabled(PostProcessLayer[] l)
        {
            int n = 0;
            foreach (var x in l) if (x != null && x.enabled) n++;
            return n;
        }

        internal sealed class Runner : MonoBehaviour
        {
            float _next;

            IEnumerator Start()
            {
                yield return new WaitForSecondsRealtime(4f);
                var layers = Object.FindObjectsOfType<PostProcessLayer>();
                PostFxOn = CountEnabled(layers) > 0;
                LogBackgroundTints();
                LogBoardMaterials();
                LogShapes();
                LogColorPipeline();
                DumpScreenUiSprites();
                try
                {
                    var bf = System.IO.Path.Combine(Application.persistentDataPath, "bench_on");
                    if (System.IO.File.Exists(bf)) PortShaderBench.Run();
                }
                catch { }
                PortLog.Write("[PortDiag] gfx=" + SystemInfo.graphicsDeviceType +
                              " colorSpace=" + QualitySettings.activeColorSpace +
                              " screen=" + Screen.width + "x" + Screen.height +
                              " postfxLayers=" + layers.Length + " enabled=" + CountEnabled(layers));
            }

            void Update()
            {
                if (Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + 2f;
                Refresh();

                try
                {
                    var dir = Application.persistentDataPath;
                    if (System.IO.File.Exists(System.IO.Path.Combine(dir, "hud_off"))) { if (!_hidden) Hide(); }
                    else if (!_userHid)
                    {
                        bool on = System.IO.File.Exists(System.IO.Path.Combine(dir, "hud_on"));
                        if (on == _hidden) _hidden = !on;
                    }
                }
                catch { }
            }

            static void LogBackgroundTints()
            {
                int n = 0;
                foreach (var sr in Object.FindObjectsOfType<SpriteRenderer>())
                {
                    if (sr == null || sr.sharedMaterial == null) continue;
                    var sh = sr.sharedMaterial.shader;
                    if (sh == null || sh.name != "Sprites/BackgroundShader") continue;
                    if (n++ >= 6) break;
                    Color mc = Color.white;
                    if (sr.sharedMaterial.HasProperty("_Color")) mc = sr.sharedMaterial.GetColor("_Color");
                    PortLog.Write("[PortDiag] bg " + sr.gameObject.name +
                                  " sprite=" + (sr.sprite != null ? sr.sprite.name : "-") +
                                  " srColor=" + sr.color + " matColor=" + mc +
                                  " tex=" + (sr.sprite != null && sr.sprite.texture != null ? sr.sprite.texture.name : "-"));
                }
                PortLog.Write("[PortDiag] bg 取样条数=" + n);
            }

            /// 屏幕右上角 HUD 图标 / 右下角按钮图标的取证: 名字、贴图、sprite.rect、缩放、颜色、shader。
            /// 目的是判断 UI 小图标的"图案显示不对"是 sprite rect(图集子区域) 取错, 还是缩放/PPU 错。
            static void DumpScreenUiSprites()
            {
                int n = 0;
                foreach (var sr in Object.FindObjectsOfType<SpriteRenderer>())
                {
                    if (sr == null || sr.sprite == null) continue;
                    var cam = Camera.main;
                    if (cam == null) break;
                    Vector3 vp = cam.WorldToViewportPoint(sr.transform.position);
                    bool topRight = vp.y > 0.80f && vp.x > 0.60f;
                    bool botRight = vp.y < 0.25f && vp.x > 0.80f;
                    if (!topRight && !botRight) continue;
                    if (n++ >= 24) break;
                    var rc = sr.sprite.rect;
                    var tex = sr.sprite.texture;
                    var mat = sr.sharedMaterial;
                    PortLog.Write("[PortDiag] ui " + (topRight ? "TR" : "BR") + " obj=" + sr.gameObject.name +
                                  " sprite=" + sr.sprite.name +
                                  " rect=(" + rc.x + "," + rc.y + "," + rc.width + "x" + rc.height + ")" +
                                  " tex=" + (tex != null ? tex.name + " " + tex.width + "x" + tex.height : "-") +
                                  " scale=" + sr.transform.lossyScale +
                                  " sort=" + sr.sortingOrder +
                                  " color=" + sr.color +
                                  " shader=" + (mat != null && mat.shader != null ? mat.shader.name : "-"));
                }
                PortLog.Write("[PortDiag] ui 取样条数=" + n);
            }


            // 一次性的色彩管线取证: 环境光/主光/阴影/全局参数/色彩空间。用来定量定位"整屏偏灰偏暗"。
            static void LogColorPipeline()
            {
                PortLog.Write("[ColorPipe] colorSpace=" + QualitySettings.activeColorSpace +
                              " ambientMode=" + RenderSettings.ambientMode +
                              " ambientLight=" + ColorUtility.ToHtmlStringRGB(RenderSettings.ambientLight) +
                              " ambientIntensity=" + RenderSettings.ambientIntensity.ToString("F2") +
                              " skybox=" + (RenderSettings.skybox == null ? "null" : RenderSettings.skybox.name));
                PortLog.Write("[ColorPipe] shadows=" + QualitySettings.shadows +
                              " shadowDistance=" + QualitySettings.shadowDistance.ToString("F1") +
                              " shadowCascades=" + QualitySettings.shadowCascades);
                foreach (var l in Object.FindObjectsOfType<Light>())
                {
                    if (l == null) continue;
                    PortLog.Write("[ColorPipe] light " + l.name + " type=" + l.type + " on=" + l.enabled +
                                  " intensity=" + l.intensity.ToString("F3") +
                                  " color=" + ColorUtility.ToHtmlStringRGB(l.color) +
                                  " shadows=" + l.shadows + " strength=" + l.shadowStrength.ToString("F2") +
                                  " dir=" + l.transform.forward.ToString("F3"));
                }
                PortLog.Write("[ColorPipe] globals _WorldSizeIncrease=" + Shader.GetGlobalFloat("_WorldSizeIncrease").ToString("F3") +
                              " _WorldSizeIncreaseNormalized=" + Shader.GetGlobalFloat("_WorldSizeIncreaseNormalized").ToString("F3") +
                              " _GridWidth=" + Shader.GetGlobalFloat("_GridWidth").ToString("F3") +
                              " _GridHeight=" + Shader.GetGlobalFloat("_GridHeight").ToString("F3") +
                              " _GridAlpha=" + Shader.GetGlobalFloat("_GridAlpha").ToString("F3") +
                              " _AnimationTime=" + Shader.GetGlobalFloat("_AnimationTime").ToString("F3"));
                var cam = Camera.main;
                if (cam != null)
                    PortLog.Write("[ColorPipe] cam " + cam.name + " hdr=" + cam.allowHDR + " msaa=" + cam.allowMSAA +
                                  " clearFlags=" + cam.clearFlags + " bg=" + ColorUtility.ToHtmlStringRGB(cam.backgroundColor) +
                                  " renderPath=" + cam.actualRenderingPath);
            }

            // v0.88: 卡场上沿那条黑带, 现场唯一的"巨量 quad"就是 PackLine 里的 Shapes/Rect Opaque
            // (bounds=49152x32768)。要判断它是"材质色被写成黑"还是"尺寸/圆角算错", 必须把每个
            // Shapes 渲染器真实生效的 _Color/_Rect/_CornerRadii/_Thickness 和变换缩放打出来。
            static void LogShapes()
            {
                int n = 0;
                foreach (var r in Object.FindObjectsOfType<Renderer>())
                {
                    if (r == null || r.sharedMaterial == null || r.sharedMaterial.shader == null) continue;
                    string sn = r.sharedMaterial.shader.name;
                    if (!sn.StartsWith("Shapes/")) continue;
                    if (n >= 24) break;
                    n++;
                    var m = r.sharedMaterial;
                    var mpb = new MaterialPropertyBlock();
                    r.GetPropertyBlock(mpb);
                    var cMat = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.magenta;
                    Color cBlk = cMat;
                    try { cBlk = mpb.GetColor("_Color"); } catch { }
                    var rectMat = m.HasProperty("_Rect") ? m.GetVector("_Rect") : Vector4.zero;
                    Vector4 rectBlk = rectMat;
                    try { rectBlk = mpb.GetVector("_Rect"); } catch { }
                    var radMat = m.HasProperty("_CornerRadii") ? m.GetVector("_CornerRadii") : Vector4.zero;
                    Vector4 radBlk = radMat;
                    try { radBlk = mpb.GetVector("_CornerRadii"); } catch { }
                    float thick = m.HasProperty("_Thickness") ? m.GetFloat("_Thickness") : 0f;
                    float ft = m.HasProperty("_FillType") ? m.GetFloat("_FillType") : 0f;
                    Vector3 ls = r.transform.lossyScale;
                    PortLog.Write("[PortShapes] " + r.name + " sh=" + sn
                        + " colMat=" + ColorUtility.ToHtmlStringRGBA(cMat) + " colBlk=" + ColorUtility.ToHtmlStringRGBA(cBlk)
                        + " rectMat=" + rectMat.x + "," + rectMat.y + "," + rectMat.z + "," + rectMat.w
                        + " rectBlk=" + rectBlk.x + "," + rectBlk.y + "," + rectBlk.z + "," + rectBlk.w
                        + " radMat=" + radMat.x + "," + radMat.y + "," + radMat.z + "," + radMat.w
                        + " radBlk=" + radBlk.x + "," + radBlk.y + "," + radBlk.z + "," + radBlk.w
                        + " thick=" + thick.ToString("F3") + " fillType=" + ft.ToString("F2")
                        + " scale=" + ls.x.ToString("F0") + "," + ls.y.ToString("F0")
                        + " bounds=" + r.bounds.size.x.ToString("F0") + "x" + r.bounds.size.z.ToString("F0")
                        + " pos=" + r.transform.position.x.ToString("F1") + "," + r.transform.position.z.ToString("F1"));
                }
                PortLog.Write("[PortShapes] 共 " + n + " 个 Shapes 渲染器");
            }

            static void LogBoardMaterials()
            {
                var names = new[] { "Custom/FloorShader", "Custom/FloorShaderIsland", "Custom/FloorShaderForest", "Custom/GridShader", "Custom/CardShaderTest" };
                foreach (var r in Object.FindObjectsOfType<Renderer>())
                {
                    if (r == null || r.sharedMaterial == null || r.sharedMaterial.shader == null) continue;
                    string sn = r.sharedMaterial.shader.name;
                    bool hit = false;
                    foreach (var n in names) if (sn == n) { hit = true; break; }
                    if (!hit) continue;
                    var m = r.sharedMaterial;
                    var mbp = new MaterialPropertyBlock();
                    r.GetPropertyBlock(mbp);
                    string props = "";
                    foreach (var pn in new[] { "_Color", "_Color2", "_StoneColor", "_StoneEdge", "_EdgeColor", "_IconColor" })
                    {
                        if (!m.HasProperty(pn)) continue;
                        Color c = m.GetColor(pn);
                        if (!mbp.isEmpty) { try { c = mbp.GetColor(pn); } catch { } }
                        props += " " + pn + "=" + ColorUtility.ToHtmlStringRGB(c);
                    }
                    PortLog.Write("[PortDiag] mat " + sn + " renderer=" + r.name + props);
                }
            }

            static void Refresh()
            {
                _lines.Clear();
                _lines.Add("gfx=" + SystemInfo.graphicsDeviceType + "  colorSpace=" + QualitySettings.activeColorSpace);

                Camera main = null;
                var cams = Object.FindObjectsOfType<Camera>();
                foreach (var c in cams) if (c != null && c.isActiveAndEnabled && (main == null || c.depth > main.depth)) main = c;
                if (main != null)
                    _lines.Add("cam " + main.name + " bg=" + ColorUtility.ToHtmlStringRGB(main.backgroundColor) +
                               " clear=" + main.clearFlags + " hdr=" + main.allowHDR);
                _lines.Add("cameras=" + cams.Length + " renderers=" + Object.FindObjectsOfType<Renderer>().Length);

                var layers = Object.FindObjectsOfType<PostProcessLayer>();
                _lines.Add("postfx layers=" + layers.Length + " enabled=" + CountEnabled(layers));

                var vols = Object.FindObjectsOfType<PostProcessVolume>();
                for (int i = 0; i < vols.Length && i < 4; i++)
                {
                    var v = vols[i];
                    if (v == null) continue;
                    string prof = "null";
                    try { if (v.sharedProfile != null) prof = v.sharedProfile.name; } catch { }
                    _lines.Add("vol " + v.name + " w=" + v.weight.ToString("F2") + " " + prof);
                }

                _lines.Add("cardart shader=" + (PortCardArtFix.ShaderFound ? "ok" : "missing") +
                           " matched=" + PortCardArtFix.Matched + " swapped=" + PortCardArtFix.Swapped +
                           " flip=" + PortCardArtFix.FlipFixed);
            }

            static void Hide()
            {
                _hidden = true; _userHid = true;
                PortLog.Write("[PortDiag] 用户隐藏了 HUD");
            }

            void OnGUI()
            {
                try { DrawHud(); } catch (System.Exception e) { PortLog.Write("[PortDiag] HUD 异常: " + e.Message); _hidden = true; }
            }

            void DrawHud()
            {
                if (_hidden) return;
                if (!Debug.isDebugBuild)
                {
                    try { if (!System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "debug_hud"))) return; }
                    catch { return; }
                }
                if (_hideAt == 0f) _hideAt = Time.unscaledTime + 120f;
                if (Time.unscaledTime > _hideAt) return;
                if (_lines.Count == 0) Refresh();

                int fs = Mathf.RoundToInt(Screen.height * 0.020f);
                var st = new GUIStyle(GUI.skin.label) { fontSize = fs, wordWrap = false };
                st.normal.textColor = Color.white;

                float w = Screen.width * 0.60f;
                float h = fs * 1.25f * (_lines.Count + 0.8f);
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(6, 6, w, h), Texture2D.whiteTexture);
                GUI.color = Color.white;

                float y = 10;
                for (int i = 0; i < _lines.Count; i++)
                {
                    GUI.Label(new Rect(14, y, w - 20, fs * 1.25f), _lines[i], st);
                    y += fs * 1.25f;
                }

                var btn = new GUIStyle(GUI.skin.button) { fontSize = fs };
                float bw = Screen.width * 0.175f, bh = fs * 2.1f;

                if (GUI.Button(new Rect(6, h + 14, bw, bh), PostFxOn ? "后处理 ON" : "后处理 OFF", btn))
                {
                    PostFxOn = !PostFxOn;
                    foreach (var l in Object.FindObjectsOfType<PostProcessLayer>())
                        if (l != null) l.enabled = PostFxOn;
                    PortLog.Write("[PortDiag] postfx -> " + PostFxOn);
                    _hideAt = Time.unscaledTime + 120f;
                }
                if (GUI.Button(new Rect(6 + bw + 10, h + 14, bw, bh), "背景 tint↺", btn))
                {
                    int n = 0;
                    foreach (var sr in Object.FindObjectsOfType<SpriteRenderer>())
                    {
                        if (sr == null || sr.sharedMaterial == null || sr.sharedMaterial.shader == null) continue;
                        if (sr.sharedMaterial.shader.name != "Sprites/BackgroundShader") continue;
                        sr.color = Color.white;
                        n++;
                    }
                    PortLog.Write("[PortDiag] 背景 tint 复位 n=" + n);
                    _hideAt = Time.unscaledTime + 120f;
                }
                if (GUI.Button(new Rect(6 + (bw + 10) * 2, h + 14, bw * 0.7f, bh),
                               PortCardArtFix.FlipOn ? "图案 翻" : "图案 正", btn))
                {
                    PortCardArtFix.SetFlip(!PortCardArtFix.FlipOn);
                    _hideAt = Time.unscaledTime + 120f;
                }
                if (GUI.Button(new Rect(6 + (bw + 10) * 2 + bw * 0.7f + 14, h + 14, bw, bh),
                               "图标缩放 " + PortCardArtFix.Zoom.ToString("F2"), btn))
                {
                    float z = PortCardArtFix.Zoom;
                    z = (z < 1.9f) ? 2f : (z < 2.1f ? 2.25f : 1.75f);
                    PortCardArtFix.SetZoom(z);
                    _hideAt = Time.unscaledTime + 120f;
                }
                if (GUI.Button(new Rect(6 + (bw + 10) * 2 + bw * 0.7f + 14 + bw + 10, h + 14, bw * 0.6f, bh), "隐藏", btn))
                    Hide();
                if (GUI.Button(new Rect(6, h + 14 + bh + 8, bw * 2f, bh), "靶场(shader 逐一出图)", btn))
                {
                    PortShaderBench.Run();
                    _hideAt = Time.unscaledTime + 120f;
                }
                // 原版自带的 DebugScreen(7 个页签: General/Card/Shortcut/Effect/Saves/Preset/Cutscenes)
                // 发行包里只能 F1+K+O 打开, 手机没有键盘, 这里挂一个按钮走同一个开关。
                if (GUI.Button(new Rect(6 + bw * 2f + 10, h + 14 + bh + 8, bw * 1.6f, bh), "原版调试(F1)", btn))
                {
                    PortDebugAccess.Toggle("HUD 按钮");
                    _hideAt = Time.unscaledTime + 120f;
                }
            }
        }
    }
}
