// PortCardTexProbe.cs — 卡面贴图槽取证 (v1.10)
// 症状: 手游里插画方块是纯白(浆果灌木) / 整面被图集糊住。UV 已经算对(日志 uv=0.8719,...),
// 所以怀疑进 shader 的 _IconTex/_MainTex 不是那张图。这里把"材质槽 2"的材质与属性块都打出来。
using System.Collections;
using UnityEngine;

namespace StacklandsPort
{
    public static class PortCardTexProbe
    {
        const string Tag = "[PortCardTex] ";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortCardTexProbe]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        internal sealed class Runner : MonoBehaviour
        {
            readonly MaterialPropertyBlock _pb = new MaterialPropertyBlock();
            int _n;

            IEnumerator Start()
            {
                yield return new WaitForSecondsRealtime(12f);
                Dump("12s");
                yield return new WaitForSecondsRealtime(10f);
                Dump("22s");
            }

            void Dump(string when)
            {
                _n = 0;
                foreach (var c in UnityEngine.Object.FindObjectsOfType<GameCard>())
                {
                    if (c == null || c.CardRenderer == null || !c.gameObject.activeInHierarchy) continue;
                    if (_n >= 4) break;
                    _n++;
                    try
                    {
                        var mr = c.CardRenderer;
                        var mats = mr.sharedMaterials;
                        string slots = "";
                        for (int i = 0; i < mats.Length; i++)
                            slots += i + ":" + (mats[i] == null ? "null" : mats[i].shader.name + "/" + mats[i].name) + " ";
                        mr.GetPropertyBlock(_pb, 2);
                        var m2 = mats.Length > 2 ? mats[2] : null;
                        string iconPb = TexName(_pb.GetTexture("_IconTex"));
                        string iconMat = m2 != null ? TexName(m2.GetTexture("_IconTex")) : "n/a";
                        string mainMat = m2 != null ? TexName(m2.GetTexture("_MainTex")) : "n/a";
                        string rainMat = m2 != null ? TexName(m2.GetTexture("_RainbowTex")) : "n/a";
                        var spr = c.IconRenderer != null ? c.IconRenderer.sprite : null;
                        PortLog.Write(Tag + when + " card=" + CardLabel(c) + " sprite=" + (spr == null ? "null" : spr.name) +
                                      " spriteTex=" + (spr == null || spr.texture == null ? "null" : TexName(spr.texture)) +
                                      " slots=[" + slots.Trim() + "]");
                        PortLog.Write(Tag + when + "   _IconTex pb=" + iconPb + " mat=" + iconMat +
                                      " _MainTex=" + mainMat + " _RainbowTex=" + rainMat +
                                      " _IconUV=" + (m2 != null && m2.HasProperty("_IconUV") ? m2.GetVector("_IconUV").ToString("F3") : "n/a") +
                                      " pbUV=" + _pb.GetVector("_IconUV").ToString("F3"));
                        if (m2 != null)
                            PortLog.Write(Tag + when + "   col=" + m2.GetColor("_Color").ToString("F2") +
                                          " iconCol=" + m2.GetColor("_IconColor").ToString("F2") +
                                          " hsi=" + m2.GetFloat("_HasSecondaryIcon").ToString("F2") +
                                          " chest=" + m2.GetFloat("_IsChest").ToString("F2") +
                                          " foil=" + m2.GetFloat("_Foil").ToString("F2") +
                                          " flip=" + m2.GetFloat("_FlipIcon").ToString("F2"));
                    }
                    catch (System.Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
                }
                PortLog.Write(Tag + when + " cards=" + _n);
            }

            static string CardLabel(GameCard c)
            {
                try { return c.CardData != null ? c.CardData.Name : "?"; } catch { return "?"; }
            }

            static string TexName(Object t)
            {
                var tex = t as Texture;
                return tex == null ? "null" : tex.name + ":" + tex.width + "x" + tex.height;
            }
        }
    }
}
