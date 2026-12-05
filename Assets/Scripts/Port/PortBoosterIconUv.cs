using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StacklandsPort
{
    /// <summary>
    /// 卡包正面 (v0.71):
    /// 原版 PC 里 BoostepackData.Icon 是**独立小贴图**, 08_PS 拿 t1 直接按 0..1 采样没问题。
    /// 安卓包里同一张 Sprite 被打进了图集, `PackData.Icon.texture` 拿到的是**整张图集**,
    /// 于是 `_257 = texture(t1, uv)` 采到全图集 → `_318 += _257.x*0.5` 把整张卡面糊成 0.5 灰,
    /// 角落只露出图集里一小块小图(真机截图里那个小人剪影就是这么来的)。
    ///
    /// 这里按 Sprite 的 textureRect 算出 UV 缩放/偏移, 通过 `_IconUV` 传给 shader,
    /// 让采样只落在这张精灵自己的矩形里。只改采样范围, 不动任何算式与颜色。
    /// </summary>
    public static class PortBoosterIconUv
    {
        const string Tag = "[PortBoosterIconUv] ";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortBoosterIconUv]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        internal sealed class Runner : MonoBehaviour
        {
            readonly Dictionary<int, Vector4> _logged = new Dictionary<int, Vector4>();
            readonly MaterialPropertyBlock _pb = new MaterialPropertyBlock();
            int _applied;
            float _lastLog;
            bool _geoLogged;
            readonly HashSet<int> _skipped = new HashSet<int>();

            // v1.45: 诊断日志默认全关 —— LogNear 会 FindObjectsOfType<Renderer>() 扫全场景 3700+ 个
            //   物体并拼字符串, 真机上买包时直接卡几秒; GEO/颜色/NEAR 三类都是历史取证, 留开关不再默认跑。
            const bool Verbose = false;

            // 每个卡包实例只记一次跳过原因, 免得日志刷屏
            void NoteSkip(Boosterpack bp, string why)
            {
                int id = bp.GetInstanceID();
                if (_skipped.Add(id)) PortLog.Write(Tag + "跳过 " + bp.name + " 因 " + why);
            }

            IEnumerator Start()
            {
                while (true)
                {
                    yield return new WaitForSecondsRealtime(0.4f);
                    try { Apply(); } catch (System.Exception e) { PortLog.Write(Tag + "失败 " + e.GetType().Name + " " + e.Message); }
                }
            }

            // v1.16: 卡包上有一道巨大的黄绿色刷痕, 同时罩住卡包和右下角两个按钮 —— 说明可能不是卡面材质里算出来的,
            //   而是卡包 prefab 下另有 renderer(高光片/贴图 quad)被放大。这里把它下面所有 renderer 一次性打全,
            //   下一次日志就能判定是"多了一个 mesh"还是"某个材质用了彩虹贴图"。
            void LogGeo(Boosterpack bp)
            {
                try
                {
                    var rds = bp.GetComponentsInChildren<Renderer>(true);
                    PortLog.Write(Tag + "GEO " + bp.name + " 子renderer=" + rds.Length);
                    foreach (var r in rds)
                    {
                        var b = r.bounds;
                        string mats = "";
                        foreach (var mm in r.sharedMaterials)
                            mats += (mm == null ? "(null)" : mm.name + "/" + (mm.shader == null ? "?" : mm.shader.name)) + " ";
                        PortLog.Write(Tag + "  geo " + r.GetType().Name + " '" + r.name + "' mats=" + mats
                            + " size=" + b.size.x.ToString("F3") + "," + b.size.y.ToString("F3") + "," + b.size.z.ToString("F3")
                            + " center=" + b.center.x.ToString("F2") + "," + b.center.y.ToString("F2") + "," + b.center.z.ToString("F2"));
                        foreach (var mm in r.sharedMaterials)
                        {
                            if (mm == null) continue;
                            var mt = mm.HasProperty("_MainTex") ? mm.GetTexture("_MainTex") : null;
                            var it = mm.HasProperty("_IconTex") ? mm.GetTexture("_IconTex") : null;
                            var rt = mm.HasProperty("_RainbowTex") ? mm.GetTexture("_RainbowTex") : null;
                            PortLog.Write(Tag + "    tex _MainTex=" + (mt ? mt.name : "-") + " _IconTex=" + (it ? it.name : "-")
                                + " _RainbowTex=" + (rt ? rt.name : "-")
                                + " _Foil=" + (mm.HasProperty("_Foil") ? mm.GetFloat("_Foil").ToString("F3") : "-"));
                        }
                    }
                }
                catch (System.Exception e) { PortLog.Write(Tag + "GEO 异常 " + e.Message); }
            }

            // v1.28: 卡包旁那道巨大的黄绿色圆环刷痕, GEO 已证明卡包 prefab 下只有 6 个 renderer(没有多余 quad),
            //   所以它来自**场景里别的物体**。这里把卡包周围 4 单位内、bounds 大于 1.5 的可见 renderer 全列出来,
            //   一次定性(是 paint 装饰? 阴影 blob? 高亮圈?)。
            readonly HashSet<int> _nearLogged = new HashSet<int>();

            void LogNear(Boosterpack bp)
            {
                try
                {
                    int id = bp.GetInstanceID();
                    if (!_nearLogged.Add(id)) return;
                    Vector3 p0 = bp.transform.position;
                    int n = 0;
                    foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
                    {
                        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                        if (r.transform.IsChildOf(bp.transform)) continue;
                        var b = r.bounds;
                        float d = Vector3.Distance(b.center, p0);
                        if (d > 5f) continue;
                        if (b.size.magnitude < 1.2f) continue;
                        if (n >= 14) break; n++;
                        var sr = r as SpriteRenderer;
                        string tex = "-", col = "-";
                        if (sr != null && sr.sprite != null)
                        {
                            tex = sr.sprite.texture != null ? sr.sprite.texture.name : "-";
                            col = sr.color.ToString("F2");
                        }
                        var mr = r as MeshRenderer;
                        if (mr != null && mr.sharedMaterial != null)
                        {
                            tex = mr.sharedMaterial.HasProperty("_MainTex") && mr.sharedMaterial.GetTexture("_MainTex") != null
                                ? mr.sharedMaterial.GetTexture("_MainTex").name : "-";
                            col = mr.sharedMaterial.HasProperty("_Color") ? mr.sharedMaterial.GetColor("_Color").ToString("F2") : "-";
                        }
                        PortLog.Write(Tag + "NEAR " + r.GetType().Name + " '" + r.name + "' path=" + PathOf(r.transform)
                            + " size=" + b.size.ToString("F2") + " center=" + b.center.ToString("F2")
                            + " d=" + d.ToString("F2") + " tex=" + tex + " col=" + col
                            + " mat=" + (mr != null && mr.sharedMaterial != null ? mr.sharedMaterial.name : "-"));
                    }
                    PortLog.Write(Tag + "NEAR 共 " + n + " 个");
                }
                catch (System.Exception e) { PortLog.Write(Tag + "NEAR 异常 " + e.Message); }
            }

            static string PathOf(Transform t)
            {
                var sb = new System.Text.StringBuilder();
                var stack = new List<Transform>();
                for (var x = t; x != null; x = x.parent) stack.Add(x);
                for (int i = stack.Count - 1; i >= 0; i--) { if (i < stack.Count - 1) sb.Append('/'); sb.Append(stack[i].name); }
                return sb.ToString();
            }

            void Apply()
            {
                // v0.80: v0.78 日志一直是 `在场上卡包=0`, 说明 Resources.FindObjectsOfTypeAll 这条路
                // 在运行期拿不到我们看到的那个卡包(它只装在 WorldManager 的存活列表里, 有些实例的
                // PackData/PackRenderer 在 Awake 前是空的)。改为先用游戏自己的权威列表 AllBoosters,
                // 再退回 Resources 全量扫描; 并逐实例记一次跳过原因, 下次日志直接能定位。
                // v1.10: 买到的卡包封面上一片花纹、看不到包图标 —— 根因是 _HasIcon 只有这里会置 1,
                //   而 AllBoosters 在真机日志里长期是 0 条(旧扫描拿不到场上实例), 于是 _HasIcon 保持材质默认 0,
                //   shader 里 `rain.rgb * 0.5` 这一项被整项乘 0, 封面就只剩 _MainTex(Default-Checker-Gray) 的斜纹。
                //   改为直接扫场景里所有 Boosterpack(含未激活), AllBoosters 仅作补充。
                var packs = new List<Boosterpack>();
                try
                {
                    foreach (var b in UnityEngine.Object.FindObjectsOfType<Boosterpack>(true))
                        if (b != null) packs.Add(b);
                }
                catch { }
                try
                {
                    var wm = WorldManager.instance;
                    if (wm != null && wm.AllBoosters != null)
                        foreach (var b in wm.AllBoosters) if (b != null && !packs.Contains(b)) packs.Add(b);
                }
                catch { }
                if (packs.Count == 0) return;

                int done = 0;
                foreach (var bp in packs)
                {
                    if (bp == null) continue;
                    if (bp.PackRenderer == null || bp.PackData == null)
                    {
                        NoteSkip(bp, bp.PackRenderer == null ? "无Renderer" : "无PackData");
                        continue;
                    }
                    var sp = bp.PackData.Icon;
                    if (sp == null) { NoteSkip(bp, "PackData.Icon=null(" + bp.PackData.BoosterId + ")"); continue; }
                    var tex = sp.texture;
                    if (tex == null) { NoteSkip(bp, "sprite无贴图"); continue; }

                    // v1.04: 判定改用"矩形是否小于整张贴图", 不能只看 packed。
                    // 实测 sprite.packed=False 但 texture=1024x1024、rect=210,167 671x711 ——
                    // 图集标记不可靠, 只看 packed 会把整张图集塞进卡面方块(就是截图里的灰/黑方块)。
                    Rect r = sp.textureRect;
                    if (r.width <= 0f || r.height <= 0f) r = sp.rect;
                    bool subRect = r.width < tex.width - 1f || r.height < tex.height - 1f;
                    Vector4 uv = subRect
                        ? new Vector4(r.width / tex.width, r.height / tex.height, r.x / tex.width, r.y / tex.height)
                        : new Vector4(1f, 1f, 0f, 0f);

                    // v0.90: 原版卡包图标是重复采样(08_PS L198~L204), 贴图必须 Repeat。
                    // 这张图是 Sprite 资产, 默认 Clamp —— 不改的话 uv 超过 1 会被夹住, 又变回"一整张拉满"。
                    try
                    {
                        if (tex != null && tex.wrapMode != TextureWrapMode.Repeat)
                        {
                            tex.wrapMode = TextureWrapMode.Repeat;
                            PortLog.Write(Tag + "图标贴图 wrap 改 Repeat: " + tex.name);
                        }
                    }
                    catch { }

                    // v1.29: 箔片(_RainbowTex)按视方向扭曲采样, uv 会跑出 0..1, 必须 Repeat,
                    //   否则整面被夹成一条, 真机上就是那道"黄绿大圆弧刷痕"。
                    try
                    {
                        var mr = bp.PackRenderer;
                        foreach (var mm in mr.sharedMaterials)
                        {
                            if (mm == null || !mm.HasProperty("_RainbowTex")) continue;
                            var rt = mm.GetTexture("_RainbowTex") as Texture2D;
                            if (rt != null && rt.wrapMode != TextureWrapMode.Repeat)
                            {
                                rt.wrapMode = TextureWrapMode.Repeat;
                                PortLog.Write(Tag + "箔片贴图 wrap 改 Repeat: " + rt.name);
                            }
                        }
                    }
                    catch { }

                    if (Verbose)
                    {
                        if (!_geoLogged) { _geoLogged = true; LogGeo(bp); }
                        LogNear(bp);
                    }
                    var m = bp.PackRenderer;
                    int n = m.sharedMaterials != null ? m.sharedMaterials.Length : 1;
                    for (int i = 0; i < n; i++)
                    {
                        m.GetPropertyBlock(_pb, i);
                        _pb.SetTexture("_IconTex", tex);
                        _pb.SetVector("_IconUV", uv);
                        _pb.SetFloat("_HasIcon", 1f);     // v0.81: shader 里 0.5×图标 这一项靠它开关
                        m.SetPropertyBlock(_pb, i);
                    }
                    done++;

                    // v1.28: 卡包封面到底由哪几个颜色决定 — 打印一次材质自身调色板
                    if (Verbose)
                    {
                        var sm = m.sharedMaterials[Mathf.Min(2, n - 1)];
                        if (sm != null)
                        {
                            var c0 = sm.HasProperty("_Color") ? sm.GetColor("_Color") : Color.magenta;
                            var c1 = sm.HasProperty("_Color2") ? sm.GetColor("_Color2") : Color.magenta;
                            var ic = sm.HasProperty("_IconColor") ? sm.GetColor("_IconColor") : Color.magenta;
                            var bc = sm.HasProperty("_BorderColor") ? sm.GetColor("_BorderColor") : Color.magenta;
                            PortLog.Write(Tag + "颜色 " + bp.PackData.BoosterId + " " + sm.name
                                + " _Color=" + c0 + " _Color2=" + c1 + " _IconColor=" + ic + " _BorderColor=" + bc);
                        }
                    }

                    int key = tex.GetInstanceID();
                    if (!_logged.ContainsKey(key))
                    {
                        _logged[key] = uv;
                        PortLog.Write(Tag + "pack=" + bp.PackData.BoosterId + " sprite=" + sp.name
                            + " tex=" + tex.width + "x" + tex.height + " packed=" + sp.packed
                            + (sp.packingRotation != SpritePackingRotation.None ? " 旋=" + sp.packingRotation : "")
                            + " rect=" + Mathf.RoundToInt(r.x) + "," + Mathf.RoundToInt(r.y) + " "
                            + Mathf.RoundToInt(r.width) + "x" + Mathf.RoundToInt(r.height)
                            + " uv=" + uv.x.ToString("F3") + "," + uv.y.ToString("F3") + ","
                            + uv.z.ToString("F3") + "," + uv.w.ToString("F3") + " mats=" + n);
                    }
                }
                _applied = done;
                if (Time.unscaledTime - _lastLog > 10f)
                {
                    _lastLog = Time.unscaledTime;
                    PortLog.Write(Tag + "在场上卡包=" + done + " 已记贴图=" + _logged.Count);
                }
            }
        }
    }
}
