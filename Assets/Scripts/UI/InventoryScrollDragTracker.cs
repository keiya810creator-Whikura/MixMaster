using UnityEngine;
using UnityEngine.EventSystems;

namespace MixMaster.UI
{
    // Observe gestures without replacing or consuming ScrollRect's events.
    internal sealed class InventoryScrollDragTracker : MonoBehaviour, IBeginDragHandler, IEndDragHandler
    {
        private int pointerId;
        internal bool IsDragging { get; private set; }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (IsDragging || eventData.button != PointerEventData.InputButton.Left) return;
            pointerId = eventData.pointerId;
            IsDragging = true;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (IsDragging && eventData.pointerId == pointerId) IsDragging = false;
        }

        private void OnDisable() => IsDragging = false;
        private void OnApplicationFocus(bool focused)
        {
            if (!focused) IsDragging = false;
        }
    }
}
