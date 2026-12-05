// PortCardIconUv.cs — 卡面插画/图标 UV 矩形注入 (v0.74)
//
// CardShaderTest 的 t1(_IconTex) 在运行时来自 IconRenderer.sprite.texture。PC 上每张卡的插画是独立贴图,
// 按 0..1 采样刚好；安卓包里同一张精灵被打进图集, 拿到的 texture 是整张图集, 于是整卡被图集内容糊住
// (石头卡整面变蓝灰、浆果卡整面变橙, 本质都是插画颜色盖住了纸色)。
// 这里按 sprite 的真实矩形算 UV 缩放/偏移, 注到 CardRenderer 的 2 号材质槽属性块里。
// 独立贴图时 rect==整图, uv 恒为 (1,1,0,0), 与原版行为一致, 不改变任何算式。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StacklandsPort
{
    public class PortCardIconUv : MonoBehaviour
    {
        const string Tag = "[PortCardIconUv] ";
        static PortCardIconUv _inst;
        readonly Dictionary<int, Vector4> _logged = new Dictionary<int, Vector4>();
        readonly MaterialPropertyBlock _pb = new MaterialPropertyBlock();
        static readonly HashSet<int> _hooked = new HashSet<int>();
        int _applied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("PortCardIconUv");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _inst = go.AddComponent<PortCardIconUv>();
        }

        IEnumerator Start()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(0.4f);
                try { Apply(); } catch (System.Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name); }
            }
        }

        void Apply()
        {
            // v1.68: 优先用 WorldManager.AllCards(原版自己维护的列表), 不用 FindObjectsOfTypeAll。
            // 后者每次都要遍历全场景并分配数组, 低端机上 0.4s 一次的扫描本身就是一笔开销。
            var wm = WorldManager.instance;
            var list = (wm != null) ? wm.AllCards : null;
            GameCard[] cards = null;
            int count;
            if (list != null && list.Count > 0) { count = list.Count; }
            else { cards = Resources.FindObjectsOfTypeAll<GameCard>(); count = cards.Length; }
            int done = 0;
            for (int i = 0; i < count; i++)
            {
                var c = (list != null && list.Count > 0) ? list[i] : cards[i];
                if (c == null || c.gameObject == null || !c.gameObject.activeInHierarchy) continue;
                var sr = c.IconRenderer;
                if (sr == null || sr.sprite == null) continue;
                var tex = sr.sprite.texture;
                if (tex == null) continue;
                var mr = c.CardRenderer;
                if (mr == null) continue;

                // v1.04: 同上 —— 只看"矩形是否覆盖整张贴图", 不信 sprite.packed。
                // 实测 packed=False 却是 1024 图集里的 671x711 子矩形, 之前一律走 0..1,
                // 于是整张图集被塞进卡面图标方块 → 灰/黑方块。
                Rect r = sr.sprite.textureRect;
                if (r.width <= 0f || r.height <= 0f) r = sr.sprite.rect;
                bool subRect = r.width < tex.width - 1f || r.height < tex.height - 1f;
                Vector4 uv = subRect
                    ? new Vector4(r.width / tex.width, r.height / tex.height, r.x / tex.width, r.y / tex.height)
                    : new Vector4(1f, 1f, 0f, 0f);

                _pb.Clear();                       // v1.66: 属性块必须先清, 否则上一张卡的属性会带过来
                mr.GetPropertyBlock(_pb, 2);
                _pb.SetVector("_IconUV", uv);
                mr.SetPropertyBlock(_pb, 2);
                done++;

                // v1.63 关键修复: GameCard.Update() 每帧都执行 SetColors() ->
                //   CardRenderer.SetPropertyBlock(propBlock, 2)  (GameCard.cs L625/L1035)
                // 而那个 block 里**没有** _IconUV 这一项。于是本函数 0.4s 一次的注入每帧被覆盖,
                // 卡面 t1 采样回到 0..1 全图集 → 插画整块糊住/像褪成纸色, 表现就是"时好时坏"。
                // 唯一能稳定获胜的时机是 OnWillRenderObject(所有 Update/LateUpdate 之后、该 renderer 绘制之前)。
                int goId = mr.gameObject.GetInstanceID();
                if (_hooked.Add(goId))
                    mr.gameObject.AddComponent<CardUvHook>();

                int key = tex.GetInstanceID();
                if (!_logged.ContainsKey(key))
                {
                    _logged[key] = uv;
                    PortLog.Write(Tag + "sprite=" + sr.sprite.name + " tex=" + tex.width + "x" + tex.height
                        + " packed=" + sr.sprite.packed + " rect=" + Mathf.RoundToInt(r.x) + ","
                        + Mathf.RoundToInt(r.y) + " " + Mathf.RoundToInt(r.width) + "x" + Mathf.RoundToInt(r.height)
                        + " uv=" + uv.x.ToString("F4") + "," + uv.y.ToString("F4") + ","
                        + uv.z.ToString("F4") + "," + uv.w.ToString("F4"));
                }
            }
            _applied = done;
        }
    }

    /// 每帧在真正绘制前把 _IconUV 写进该卡 2 号槽的属性块, 保证不被 GameCard.SetColors() 覆盖掉。
    public class CardUvHook : MonoBehaviour
    {
        // v1.66: 由 static 改为每实例一块。原来全工程共用一个块, GetPropertyBlock 不清空,
        // 会把上一张卡的 _Color/_IconTex/_Damaged 等一路带下去, 同名卡之间互相污染。
        readonly MaterialPropertyBlock _pb = new MaterialPropertyBlock();

        // v1.68: UV 只跟 sprite 绑定, sprite 不变就不用重算。
        // 原来每帧每次绘制都要跑 GetComponentInParent + textureRect + 4 次除法,
        // 百来张卡 × 每帧 × 多相机时是纯浪费(低端机上尤其明显)。
        GameCard _card;
        Sprite _sprite;
        Vector4 _uv;
        bool _hasUv;

        // v1.64 取证计数, 只在抓帧取证时打开(平时逐帧写字典也是白给的开销)
        public static bool Track;
        static readonly Dictionary<int, int> _calls = new Dictionary<int, int>();
        public static int CallsOf(int cardId) { int v; return _calls.TryGetValue(cardId, out v) ? v : 0; }
        public static void ResetCalls() { _calls.Clear(); }

        void Awake()
        {
            _card = GetComponentInParent<GameCard>();
        }

        void OnWillRenderObject()
        {
            if (_card == null)
            {
                _card = GetComponentInParent<GameCard>();
                if (_card == null) return;
            }
            var c = _card;

            if (Track)
            {
                int id0 = c.GetInstanceID();
                int n0; _calls.TryGetValue(id0, out n0); _calls[id0] = n0 + 1;
            }

            if (c.IconRenderer == null || c.CardRenderer == null) return;
            var sp = c.IconRenderer.sprite;
            if (sp == null) return;

            if (!_hasUv || sp != _sprite)
            {
                var tex = sp.texture;
                if (tex == null) return;
                Rect r = sp.textureRect;
                if (r.width <= 0f || r.height <= 0f) r = sp.rect;
                bool subRect = r.width < tex.width - 1f || r.height < tex.height - 1f;
                _uv = subRect
                    ? new Vector4(r.width / tex.width, r.height / tex.height, r.x / tex.width, r.y / tex.height)
                    : new Vector4(1f, 1f, 0f, 0f);
                _sprite = sp;
                _hasUv = true;
            }

            var mr = c.CardRenderer;
            _pb.Clear();
            mr.GetPropertyBlock(_pb, 2);
            _pb.SetVector("_IconUV", _uv);
            mr.SetPropertyBlock(_pb, 2);
        }
    }
}
