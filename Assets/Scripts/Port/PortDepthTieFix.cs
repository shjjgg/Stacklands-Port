// PortDepthTieFix.cs — 叠卡"下层卡被草地板吃掉"的深度并列修正 (v1.47)
//
// 真机证据 (v1.43 日志 port18, 浆果/硬币三条链的 48 点剖面):
//   卡0 z=1.218~1.921 / 卡1 1.098~1.801 / 卡2 0.978~1.681, y 分别 0.010 / 0.016 / 0.022。
//   最前那张(卡2)是纸色 248,170,103 + 黑边; 卡0、卡1 露出来的整条带子全是草地 177,227,177,
//   而且连它们自己的黑边都没有 —— 说明这两张卡的纸面在像素上被"更近"的东西整块盖掉了。
//   唯一的草地来源是 Custom/FloorShader 的大地板 (_Color=9AC19C/_Color2=B4E7B4)。
//
// 机理: 卡离地板只有 0.01~0.02, 而相机 near=0.3 / far=1000, 深度缓冲在这种距离上量化很粗,
//   卡面与地板很容易落到同一档(并列)。并列时 ZTest LEqual 两边都算过, 谁后画谁赢 ——
//   不透明队列按距离排序, 地板更远 ⇒ 后画 ⇒ 草地把纸面覆盖。放大缩小时量化档位跳动,
//   于是"闪一下、很不稳定"。最前那张因为高出 0.012(多一档)才始终赢。
//
// 修法(不碰任何 shader 算式, 不动几何, 不改原版逻辑): 把草地板材质的 renderQueue 提前到
//   卡片(2000)之前 —— 地板先写深度先上色, 卡片随后以 LEqual 在"并列"上通过并覆盖掉它。
//   视觉上与 PC 完全一致(PC 的 24 位深度本来就不会并列), 只是把并列时的赢家换成卡。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StacklandsPort
{
    public class PortDepthTieFix : MonoBehaviour
    {
        const string Tag = "[DepthTie] ";
        const int FloorQueue = 1899;      // 低于卡片 2000, 高于天空/背景

        static PortDepthTieFix _inst;
        readonly HashSet<int> _done = new HashSet<int>();
        bool _logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("PortDepthTieFix");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _inst = go.AddComponent<PortDepthTieFix>();
        }

        IEnumerator Start()
        {
            // v1.52: 停用。真机日志(v1.50)证明深度是 D24_UNorm_S8_UInt、near=0.3, z≈10m 处
            //   1 LSB ≈ 5e-6 m, 卡离地 0.010 有上千档余量 —— 根本不可能"并列", 这条假设作废;
            //   且地板顶面 y=-0.028 比卡面 0.010 还低, 几何上也压不住卡。恢复原版队列。
            PortLog.Write(Tag + "已停用(v1.52: D24 深度不可能并列, 地板 y=-0.028 在卡下方)");
            yield break;
        }

        IEnumerator StartDisabled()
        {
            // 立刻先做一次(开局地板就能被压到卡片之前), 之后自适应降频:
            // 前 20 次仍 1s 一次(场景内新渲染器可能陆续出现), 之后降到 10s 一次,
            // 避免每秒扫全场 MeshRenderer 造成买包/缩放的微卡顿。
            int tick = 0;
            while (true)
            {
                try { Apply(); } catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
                tick++;
                yield return new WaitForSecondsRealtime(tick <= 20 ? 1.0f : 10.0f);
            }
        }

        void Apply()
        {
            int changed = 0;
            var all = UnityEngine.Object.FindObjectsOfType<MeshRenderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var mr = all[i];
                if (mr == null) continue;
                var mats = mr.sharedMaterials;
                if (mats == null) continue;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat == null || mat.shader == null) continue;
                    string sn = mat.shader.name;
                    if (sn == null || !sn.Contains("FloorShader")) continue;
                    int id = mat.GetInstanceID();
                    if (mat.renderQueue == FloorQueue) { _done.Add(id); continue; }
                    mat.renderQueue = FloorQueue;
                    _done.Add(id);
                    changed++;
                    if (!_logged)
                        PortLog.Write(Tag + "地板材质提前队列: " + mat.name + " sh=" + sn
                            + " " + mr.name + " -> q=" + FloorQueue);
                }
            }
            if (changed > 0 && !_logged) { _logged = true; PortLog.Write(Tag + "共调整 " + changed + " 个地板材质"); }
        }
    }
}
