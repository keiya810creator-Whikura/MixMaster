using System.Runtime.CompilerServices;
using TMPro;

namespace MixMaster.UI
{
    /// <summary>Inventory rows and detail sheets reflow at a fixed legible size.</summary>
    internal static class InventoryTextStyle
    {
        private static readonly ConditionalWeakTable<TMP_Text, object> fixedLabels =
            new ConditionalWeakTable<TMP_Text, object>();
        private static readonly object Marker = new object();

        public static void Fixed(TMP_Text text, float size)
        {
            if (text == null) return;
            fixedLabels.GetValue(text, _ => Marker);
            text.enableAutoSizing = false;
            text.fontSizeMin = size;
            text.fontSizeMax = size;
            text.fontSize = size;
        }

        public static bool IsFixed(TMP_Text text) =>
            text != null && fixedLabels.TryGetValue(text, out _);
    }
}
