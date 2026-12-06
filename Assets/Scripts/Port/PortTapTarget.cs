// PortTapTarget.cs — 极简点击热区(透明 Image + 本组件), 用于给原版 UI 的某个格子补点击行为。
#if UNITY_EDITOR || UNITY_ANDROID
using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace StacklandsPort
{
    public class PortTapTarget : MonoBehaviour, IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
    {
        public Action OnTap;
        bool _down;

        public void OnPointerDown(PointerEventData e) { _down = true; }
        public void OnPointerUp(PointerEventData e) { _down = false; }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging) return;          // 拖动/拖卡经过不算点
            if (e.pointerId >= 0 && e.button != PointerEventData.InputButton.Left) return;
            try { OnTap?.Invoke(); }
            catch (Exception ex) { PortLog.Write("[PortTapTarget] " + ex.GetType().Name + " " + ex.Message); }
        }
    }
}
#endif
