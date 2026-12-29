using System;

namespace MixMaster.UI
{
    internal static class InventorySheetGeometry
    {
        public const float HeaderHeight = 104f;
        public const float BottomPadding = 12f;
        private const float MinHeight = 240f;
        private const float MaxHeightFraction = .90f;

        public static float SanitizeContent(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, value);

        public static float PanelHeight(float availableHeight, float contentHeight)
        {
            if (float.IsNaN(availableHeight) || float.IsInfinity(availableHeight) || availableHeight <= 0f)
                availableHeight = 1200f;
            float maximum = Math.Max(1f, availableHeight * MaxHeightFraction);
            float minimum = Math.Min(MinHeight, maximum);
            return Math.Min(maximum, Math.Max(minimum, HeaderHeight + BottomPadding + SanitizeContent(contentHeight)));
        }

        public static float ScrollOffset(float previous, float contentHeight, float panelHeight)
        {
            if (float.IsNaN(previous) || float.IsInfinity(previous)) previous = 0f;
            float viewportHeight = Math.Max(0f, panelHeight - HeaderHeight - BottomPadding);
            return Math.Min(Math.Max(0f, SanitizeContent(contentHeight) - viewportHeight), Math.Max(0f, previous));
        }

        // Only the portion of a downward drag that the content could not
        // consume belongs to the sheet. All quantities are in canvas units.
        public static float UnconsumedDownwardDrag(float downward, float offsetFromTop)
        {
            if (float.IsNaN(downward) || float.IsInfinity(downward)) return 0f;
            return Math.Max(0f, downward - SanitizeContent(offsetFromTop));
        }

        public static bool ShouldDismiss(float distance, float velocity, float panelHeight) =>
            distance >= Math.Max(64f, panelHeight * .19f) ||
            (distance >= 36f && velocity >= 800f);
    }
}
