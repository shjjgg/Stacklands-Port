using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StacklandsPort
{
    /// <summary>
    /// 卡面图标修正 (v0.43)。
    ///
    /// 取证(反编译 GameCard.cs + 预制体结构):
    ///   卡面不是 SpriteRenderer 画的 —— GameCard.prefab 里 IconRenderer 的 m_Enabled = 0;
    ///   正面由 CardRenderer(MeshRenderer) 3 号槽材质 CardFront(Custom/CardShaderTest) 合成,
    ///   SetColors() 用 MaterialPropertyBlock 下发 _Color/_Color2/_IconColor/_IconTex。
    ///   所以之前"给 sprite 换材质"的对象是个隐藏渲染器, 日志 scan cardRenderers=0 就是这个原因。
    ///
    /// 真正的合成算法修在 shader 里(白填充→卡底色、黑描边→_IconColor)。这里只剩两件事:
    ///   1) 卡面材质的 _FlipIcon 开关(图案上下翻, 由 D3D/GL 贴图取向差异造成);
    ///   2) 把状态报给 PortDiag / 日志。
    /// </summary>
    public static class PortCardArtFix
    {
        const string Tag = "[PortCardArtFix] ";
        public static bool ShaderFound = true;
        public static int Matched;
        public static int Swapped;
        public static int FlipFixed;
        public static bool Enabled = true;
        public static bool FlipOn = false;
        public static Material OutlineMat;

        static readonly Dictionary<int, Material> _cardFronts = new Dictionary<int, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("[PortCardArtFix]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        static void CollectFronts()
        {
            _cardFronts.Clear();
            foreach (var r in Object.FindObjectsOfType<MeshRenderer>())
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length && i < 4; i++)
                {
                    var m = mats[i];
                    if (m == null || m.shader == null) continue;
                    if (m.shader.name != "Custom/CardShaderTest") continue;
                    // v1.66: 卡面 shader 声明过 INSTANCING_ON 却没有 per-instance 矩阵宏。
                    // 材质一旦开启 GPU 实例化, 同材质的第 2 张卡起会被并进同一次实例化绘制,
                    // 每张卡都拿同一个 unity_ObjectToWorld → 卡纸四边形塌掉, 只剩名字/徽标。
                    // 这就是"场景里出现同名卡才坏"的根因, 这里把实例化关死。
                    if (m.enableInstancing)
                    {
                        m.enableInstancing = false;
                        PortLog.Write(Tag + "关闭实例化 " + m.name);
                    }
                    _cardFronts[m.GetInstanceID()] = m;
                }
            }
        }

        public static void SetEnabled(bool on)
        {
            Enabled = on;
            PortLog.Write(Tag + "SetEnabled " + on);
        }

        public static void SetFlip(bool on)
        {
            FlipOn = on;
            CollectFronts();
            foreach (var m in _cardFronts.Values)
                if (m.HasProperty("_FlipIcon")) m.SetFloat("_FlipIcon", on ? 1f : 0f);
            Matched = _cardFronts.Count;
            PortLog.Write(Tag + "SetFlip " + on + " cardFrontMats=" + _cardFronts.Count);
        }

        public static float Zoom = 1.75f;

        public static void SetZoom(float z)
        {
            Zoom = z;
            CollectFronts();
            foreach (var m in _cardFronts.Values)
                if (m.HasProperty("_IconZoom")) m.SetFloat("_IconZoom", z);
            PortLog.Write(Tag + "SetZoom " + z + " cardFrontMats=" + _cardFronts.Count);
        }

        public static void DumpCardMaterials()
        {
            var seen = new HashSet<string>();
            foreach (var r in Object.FindObjectsOfType<MeshRenderer>())
            {
                if (r == null || r.sharedMaterial == null) continue;
                var m = r.sharedMaterial;
                var sh = m.shader;
                string key = (sh != null ? sh.name : "null") + " | " + m.name;
                if (!seen.Contains(key) && seen.Count < 12)
                {
                    seen.Add(key);
                    string extra = "";
                    if (sh != null && sh.name.StartsWith("Custom/Floor"))
                    {
                        // v1.06: _WorldSizeIncrease 只声明在 shader 里、不在 Properties 里, GetFloat 会抛
                        //   "doesn't have a float or range property"(v1.05 日志里 7 条就是这个), 改读全局。
                        //   _Rect 在 PC 材质里按 Color 序列化, GetVector 拿不到时按 Color 读。
                        Vector4 rc = new Vector4(float.NaN, 0, 0, 0);
                        try { if (m.HasProperty("_Rect")) rc = m.GetVector("_Rect"); else rc = m.GetColor("_Rect"); } catch { }
                        extra = " _Rect=" + rc.x.ToString("F3") + "," + rc.y.ToString("F3") + "," +
                                rc.z.ToString("F3") + "," + rc.w.ToString("F3") +
                                " wsi=" + Shader.GetGlobalFloat("_WorldSizeIncrease").ToString("F3");
                    }
                    PortLog.Write(Tag + "meshmat " + key + " renderer=" + r.name +
                                  " supported=" + (sh != null && sh.isSupported) + extra);
                }
            }
            PortLog.Write(Tag + "meshmat distinct=" + seen.Count);

            // Sprite 侧: 卡面图标用的是哪个物件、材质、是否启用
            var seen2 = new HashSet<string>();
            foreach (var sr in Object.FindObjectsOfType<SpriteRenderer>())
            {
                if (sr == null) continue;
                string shn = (sr.sharedMaterial != null && sr.sharedMaterial.shader != null) ? sr.sharedMaterial.shader.name : "null";
                string sn = sr.sprite != null ? sr.sprite.name : "-";
                string key = sr.gameObject.name + " | " + shn + " | " + sn;
                if (seen2.Contains(key) || seen2.Count >= 16) continue;
                seen2.Add(key);
                PortLog.Write(Tag + "spritemat " + key + " enabled=" + sr.enabled +
                              " active=" + sr.gameObject.activeInHierarchy +
                              " color=" + ColorUtility.ToHtmlStringRGB(sr.color) +
                              " flipY=" + sr.flipY);
            }
            PortLog.Write(Tag + "spritemat distinct=" + seen2.Count);
        }

        public static void Scan()
        {
            CollectFronts();
            Matched = _cardFronts.Count;
            PortLog.Write(Tag + "scan cardFrontMats=" + Matched + " flip=" + FlipOn);
        }

        internal sealed class Runner : MonoBehaviour
        {
            IEnumerator Start()
            {
                yield return new WaitForSecondsRealtime(8f);
                DumpCardMaterials();
                for (int i = 0; i < 3; i++)
                {
                    Scan();
                    yield return new WaitForSecondsRealtime(3f);
                }
            }
        }
    }
}
