using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Action is fired once after a deliberate hold, never in addition to
    // the ordinary onClick. Keep click suppression through pointer release.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    internal sealed class FilterChipLongPress : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private const float HoldSeconds = .55f;
        private Button button;
        private Action action;
        private PointerEventData pointer;
        private int? pointerId;
        private float deadline;
        private bool triggered;
        private int suppressedFrame = -1;

        internal bool SuppressTap => triggered || suppressedFrame == Time.frameCount;

        internal static FilterChipLongPress Attach(Button target, Action held)
        {
            if (target == null) return null;
            var control = target.GetComponent<FilterChipLongPress>();
            if (control == null) control = target.gameObject.AddComponent<FilterChipLongPress>();
            control.button = target;
            control.action = held;
            return control;
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data == null || pointerId.HasValue || data.button != PointerEventData.InputButton.Left ||
                button == null || !button.IsInteractable() || action == null) return;
            pointer = data;
            pointerId = data.pointerId;
            triggered = false;
            suppressedFrame = -1;
            deadline = Time.unscaledTime + HoldSeconds;
        }

        private void Update()
        {
            if (!pointerId.HasValue || triggered) return;
            if (button == null || !button.IsInteractable() || !button.IsActive())
            {
                Cancel();
                return;
            }
            if (Time.unscaledTime < deadline) return;
            triggered = true;
            suppressedFrame = Time.frameCount;
            // Unity's input module checks eligibleForClick after pointer-up.
            // Mark it first, before the modal blocks further pointer-enter.
            if (pointer != null) pointer.eligibleForClick = false;
            action?.Invoke();
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (data == null || pointerId != data.pointerId) return;
            if (triggered)
            {
                data.eligibleForClick = false;
                suppressedFrame = Time.frameCount;
            }
            Cancel();
        }

        public void OnPointerExit(PointerEventData data)
        {
            if (data != null && pointerId == data.pointerId && !triggered) Cancel();
        }

        private void OnDisable() => Cancel();

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Cancel();
        }

        private void Cancel()
        {
            if (triggered)
            {
                if (pointer != null) pointer.eligibleForClick = false;
                suppressedFrame = Time.frameCount;
            }
            pointer = null;
            pointerId = null;
            triggered = false;
        }
    }
}
