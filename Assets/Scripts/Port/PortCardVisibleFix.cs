// PortCardVisibleFix.cs — 修 "卡体整块不画、只剩名字浮在草地上" 的代码根因
//
// 代码根因(原版 GameCard.cs, 未混淆):
//   L1141-1179  bool active = true;
//               if (IsEquipped)  if (EquipmentHolder.ShowInventory && !BeingDragged) {...姿态} else if (!BeingDragged) active = false;
//               else if (IsWorking) if (WorkerHolder.ShowInventory && !BeingDragged) {...姿态} else if (!BeingDragged) active = false;
//   L1180       PerformanceHelper.SetActive(Visuals.gameObject, active);
//   ⇒ 被放到宿主卡上的"工人卡/装备卡"(IsWorking / IsEquipped) 在宿主 ShowInventory==false 时,
//     Visuals 整体 SetActive(false), 而名字 TMP 在 Visuals 之外 ⇒ 屏幕上只剩名字(+计数徽标)。
//   这些卡本该"画在宿主的工人/装备槽位里"(L1160 GetTransformAtIndex), 前提是宿主 ShowInventory==true。
//
// 为什么 PC 没这问题、安卓有:
//   ShowInventory 只有三条置 true 的路: GameCard.ToggleInventory()(点击 InventoryInteractable, L903-918)、
//   Worker.TryEquipOnCard()(Worker.cs:156)、Equipable.cs:65。
//   而 GameCard.LateUpdate L1044-1058 在 Child!=null(非装备) / BeingDragged / InAttack 时会强制
//   ShowInventory=false。PC 靠鼠标悬停 WorldManager.cs:1033 的 toggle_inventory 随时重开;
//   触屏按下即 StartDragging(WorldManager.cs:1024), Clicked() 不再触发 ⇒ 一旦进入 IsWorking/IsEquipped 就永久隐身。
//
// 与之独立、同源的第二处(暂停时那条"竖细线"):
//   L1117  flipTimer += Time.deltaTime * WorldManager.instance.PhysicsTimeScale;
//   WorldManager.cs:333-345 PhysicsTimeScale 在 !IsPlaying 时返回 0 ⇒ flipTimer 停摆 ⇒ FaceUp 永远 false
//   ⇒ L1171 curZ 锁在 270 (Parent!=null 直接 = b3) ⇒ 卡立在 90° 侧棱朝相机, 只剩一条竖线 + 名字。
//
// 本脚本只还原"该看见的卡要被画出来"，不改任何原版视觉参数：
//   A) 宿主 ShowInventory 为 false 导致 工人/装备 隐身 → 把宿主置 true(等价 PC 悬停)
//   B) 暂停态 PhysicsTimeScale==0 导致新卡永不翻正 → 直接 FaceUp=true
#if UNITY_EDITOR || UNITY_ANDROID
using UnityEngine;
using StacklandsPort;

public class PortCardVisibleFix : MonoBehaviour
{
    static PortCardVisibleFix _inst;
    float _t;
    int _lastKey = -1;
    int _sumHost, _sumFace, _sumUpright;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_inst != null) return;
        var go = new GameObject("PortCardVisibleFix");
        DontDestroyOnLoad(go);
        _inst = go.AddComponent<PortCardVisibleFix>();
    }

    void Update()
    {
        var wm = WorldManager.instance;
        if (wm == null) return;
        var cards = wm.AllCards;
        if (cards == null) return;

        bool paused = wm.PhysicsTimeScale == 0f;
        int host = 0, face = 0, upright = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (c == null || c.IsDemoCard || c.BeingDragged) continue;

            if (c.IsWorking && c.WorkerHolder != null && !c.WorkerHolder.ShowInventory)
            {
                c.WorkerHolder.ShowInventory = true;
                host++;
            }
            if (c.IsEquipped && c.EquipmentHolder != null && !c.EquipmentHolder.ShowInventory)
            {
                c.EquipmentHolder.ShowInventory = true;
                host++;
            }
            if (paused && !c.FaceUp)
            {
                c.FaceUp = true;
                face++;
            }

            // C) v1.65: 卡"立起来"变成一条细线。
            //    原版躺在桌面时 root 的欧拉角 x 只能是 270(FaceUp) 或 90(背面), z=0;
            //    x 落在 0/180 附近 = plane 与视线共面 -> 屏幕里只剩一条 1px 的线(截图里的幽灵卡就是它)。
            //    这里只清理"落单的普通卡", 工作/装备中的卡由宿主槽位定位, 不动。
            if (!c.IsDemoCard && c.Parent == null && !c.IsWorking && !c.IsEquipped)
            {
                float ex = c.transform.eulerAngles.x;
                if (ex < 25f || Mathf.Abs(ex - 180f) < 25f)
                {
                    var le = c.transform.localEulerAngles;
                    float want = c.FaceUp ? 90f : 270f;
                    c.transform.localRotation = Quaternion.Euler(want, le.y, 0f);
                    upright++;
                }
            }
        }
        _sumHost += host;
        _sumFace += face;
        _sumUpright += upright;

        _t += Time.deltaTime;
        if (_t < 3f) return;
        _t = 0f;
        int key = cards.Count * 1000000 + (_sumHost % 1000) * 1000 + (_sumFace % 1000);
        if (key == _lastKey) return;
        _lastKey = key;
        PortLog.Write("[CardVisibleFix] 本帧本次 开宿主=" + host + " 翻正=" + face + " 扶平=" + upright +
                      " 累计 开宿主=" + _sumHost + " 翻正=" + _sumFace + " 扶平=" + _sumUpright +
                      " 卡数=" + cards.Count + " PhysicsTimeScale=" + wm.PhysicsTimeScale.ToString("F2") +
                      " IsPlaying=" + (wm.PhysicsTimeScale > 0f));
    }
}
#endif
