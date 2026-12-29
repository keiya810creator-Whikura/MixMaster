using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>Normal scroll behaviour until a continuous downward gesture
    /// reaches the top, then hand its remaining movement to the sheet.</summary>
    internal sealed class InventorySheetBodyScrollRect : ScrollRect
    {
        internal InventoryBottomSheet Sheet { get; set; }
        private bool tracking, sheetOwnsGesture;
        private int pointerId;
        private float lastY;

        public override void OnBeginDrag(PointerEventData eventData)
        {
            if (tracking || eventData.button != PointerEventData.InputButton.Left) return;
            base.OnBeginDrag(eventData);
            tracking = Sheet != null && Sheet.TryPointerY(eventData, out lastY);
            pointerId = eventData.pointerId;
            sheetOwnsGesture = false;
        }

        public override void OnDrag(PointerEventData eventData)
        {
            if (!tracking)
            {
                base.OnDrag(eventData);
                return;
            }
            if (eventData.pointerId != pointerId) return;
            if (!Sheet.TryPointerY(eventData, out float y)) return;
            if (sheetOwnsGesture)
            {
                if (!Sheet.MoveBodySwipe(eventData))
                {
                    // Reversing into the scroll restores its ordinary drag
                    // origin at the current pointer instead of jumping.
                    sheetOwnsGesture = false;
                    base.OnBeginDrag(eventData);
                }
                lastY = y;
                return;
            }

            float before = content != null ? Mathf.Max(0f, content.anchoredPosition.y) : 0f;
            float excess = InventorySheetGeometry.UnconsumedDownwardDrag(lastY - y, before);
            base.OnDrag(eventData);
            lastY = y;
            if (excess <= 0f || content == null || content.anchoredPosition.y > .5f ||
                !Sheet.TryBeginBodySwipe(eventData, excess)) return;
            base.OnEndDrag(eventData);
            StopMovement();
            sheetOwnsGesture = true;
        }

        public override void OnEndDrag(PointerEventData eventData)
        {
            if (!tracking)
            {
                base.OnEndDrag(eventData);
                return;
            }
            if (eventData.pointerId != pointerId) return;
            if (sheetOwnsGesture) Sheet.EndBodySwipe(eventData);
            else base.OnEndDrag(eventData);
            tracking = sheetOwnsGesture = false;
        }

        protected override void OnDisable()
        {
            tracking = sheetOwnsGesture = false;
            base.OnDisable();
        }
    }
}
