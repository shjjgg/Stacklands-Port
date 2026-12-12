// PortGridPlane.cs — 把格线面贴到卡片平面 (v1.88)
//
// 现象: 点「对齐」闪出来的格线，和卡片/牌桌一格对不上，看上去整体偏上。
// 根因: 原版 GridQuad.Update 每帧把自己放在 y = 0.2（离地 20cm 浮空），而卡片在 y ≈ 0。
//   透视相机下"更靠近相机的平面"会被放大 —— 同一个世界格点，画在 y=0.2 上投影出来比画在 y=0
//   上离屏幕中心更远，于是整片格线相对卡片呈放射状偏移(画面上看就是偏上/偏外)。
//   原版 PC 也有这 0.2，只是那一闪很暗很短，不容易被察觉；手机上格线更亮更清楚，偏移就露出来了。
// 处理: 只把这一层的 y 拉回卡片平面(0.003，留 3mm 防 Z-fighting)，x/z 与世界相位完全不动，
//   格距 0.75/0.85、线相位在 (k+0.5) 格处、卡片吸附在格心 —— 这些原版口径一律不改。
// 影响面: 只动 GridQuad 的高度，不碰任何游戏逻辑与其它渲染。
using UnityEngine;

namespace StacklandsPort
{
    public class PortGridPlane : MonoBehaviour
    {
        const string Tag = "[PortGridPlane] ";
        const float CardPlaneY = 0.003f;

        GridQuad[] _quads;
        float _nextScan;
        float _lastLog = -999f;
        bool _logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("PortGridPlane");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<PortGridPlane>();
        }

        void LateUpdate()
        {
            // GridQuad 在 Update 里把 y 写回 0.2，这里必须每帧(且在它之后)覆盖
            if (_quads == null || Time.unscaledTime > _nextScan)
            {
                _nextScan = Time.unscaledTime + 5f;
                try { _quads = FindObjectsOfType<GridQuad>(); } catch { _quads = null; }
            }
            if (_quads == null || _quads.Length == 0) return;

            int fixedCount = 0;
            float y = 0f;
            for (int i = 0; i < _quads.Length; i++)
            {
                var q = _quads[i];
                if (q == null) continue;
                var t = q.transform;
                var p = t.position;
                y = p.y;
                if (Mathf.Abs(p.y - CardPlaneY) > 0.0005f)
                {
                    p.y = CardPlaneY;
                    t.position = p;
                    fixedCount++;
                }
            }
            if (!_logged || Time.unscaledTime - _lastLog > 60f)
            {
                _logged = true;
                _lastLog = Time.unscaledTime;
                PortLog.Write(Tag + "格线面 " + _quads.Length + " 个, 上一帧 y=" + y.ToString("F3")
                    + " → " + CardPlaneY.ToString("F3") + " (原版 0.2, 贴卡片平面)");
            }
        }
    }
}