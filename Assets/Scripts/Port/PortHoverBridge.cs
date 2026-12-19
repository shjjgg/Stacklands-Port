using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace StacklandsPort
{
    /// <summary>
    /// v1.42: 触屏没有"悬停" —— 主意/图鉴/成就条目点了不出说明, 红点也永远不消。
    ///
    /// 反编译根因(不是我们的 bug, 是 PC 代码在 Touch 方案下没有分支):
    ///  - InputController.IsUsingMouse = !(Controller || Touch) && Mouse.current != null
    ///      → 安卓 CurrentScheme=Touch, 直接 false。
    ///  - GameCanvas.UpdateCustomButtonHovered 一进门就是
    ///      if (!IsUsingMouse || ...) return;  → 全场景 CustomButton.IsHovered 永远是 false。
    ///  - IdeaElement.Update: if (IsHovered || IsSelected) { ...InfoBoxTitle/Text...; NewKnowledgeIds.Remove }
    ///      → 说明永远不写, 红点(IsNew)永远不清。
    ///  - ShowInfoBox.Update 只认 KeyboardMouse / Controller 两种方案 → Touch 下信息框整块不工作。
    ///  - CustomButton.IsSelected 又要求 CurrentSchemeIsController → 触屏也不成立。
    /// 结果: 触屏点一下只有 Clicked 生效, "悬停语义"整块缺失。
    ///
    /// 做法(不改游戏逻辑, 只补悬停语义):
    ///  - 每帧读 Pointer.current(触摸/鼠标同一接口), 在按下期间用 EventSystem.RaycastAll 找到
    ///    最上层的 CustomButton, 把它的 IsHovered 置 true(其余置 false), 抬起后保留 0.25s 再清。
    ///  - 这样 IdeaElement / CardopediaEntryElement / AchievementElement 的 Update 会照 PC 的
    ///    路径自己写 InfoBox, 自己清红点 —— 不复制游戏逻辑, 只把"指针在哪"补给它。
    ///  - 只认 CustomButton, 不碰卡牌拖拽(Draggable/GameCard 的 Hover 是 WorldManager 的另一套)。
    /// </summary>
    public class PortHoverBridge : MonoBehaviour
    {
        const string Tag = "[Hover]";
        const float HoldAfterRelease = 0.25f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!PortMobileGate.Active) return;   // v1.92: 桌面 WebGL 原版鼠标悬停本来就能用
            var go = new GameObject("[PortHoverBridge]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PortHoverBridge>();
        }

        CustomButton _cur;
        float _releaseAt = -1f;
        int _loggedName;

        void Update()
        {
            try { Poll(); }
            catch (Exception e) { PortLog.Write(Tag + "异常 " + e.GetType().Name + " " + e.Message); }
        }

        void Poll()
        {
            var es = EventSystem.current;
            if (es == null) return;
            var p = Pointer.current;
            if (p == null) return;

            bool pressed = p.press.isPressed;
            Vector2 pos = p.position.ReadValue();

            if (pressed) _releaseAt = Time.unscaledTime + HoldAfterRelease;
            else if (Time.unscaledTime > _releaseAt) { SetCur(null); return; }

            CustomButton target = null;
            var ped = new PointerEventData(es) { position = pos };
            var hits = new List<RaycastResult>();
            es.RaycastAll(ped, hits);
            for (int i = 0; i < hits.Count; i++)
            {
                var go = hits[i].gameObject;
                if (go == null) continue;
                var cb = go.GetComponentInParent<CustomButton>();
                if (cb == null || !cb.ButtonEnabled) continue;
                target = cb;
                break;
            }
            SetCur(target);
        }

        void SetCur(CustomButton cb)
        {
            if (cb == _cur)
            {
                if (cb != null) cb.IsHovered = true;   // 每帧重写, 防被 GameCanvas 清掉
                return;
            }
            if (_cur != null) _cur.IsHovered = false;
            _cur = cb;
            if (cb != null)
            {
                cb.IsHovered = true;
                if (_loggedName++ < 40)
                    PortLog.Write(Tag + "悬停 " + Path(cb.transform) + " parentScreen=" + (cb.parentScreen != null ? cb.parentScreen.GetType().Name : "null"));
            }
        }

        static string Path(Transform t)
        {
            string s = t.name;
            for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
