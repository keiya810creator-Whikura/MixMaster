using System;
using MixMaster.UI;

public static class InventoryBottomSheetTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        checks++;
    }

    public static void Main()
    {
        for (int available = 500; available <= 2600; available += 25)
        {
            float previousHeight = 0;
            for (int content = 0; content <= 6000; content += 17)
            {
                float h = InventorySheetGeometry.PanelHeight(available, content);
                Check(h >= previousHeight, "Panel grows with content");
                Check(h <= available * .90f + .01f, "Panel never covers the full viewport");
                Check(h >= 240f, "Short details retain header and reasonable body");
                float maxScroll = Math.Max(0, content - Math.Max(0, h -
                    InventorySheetGeometry.HeaderHeight - InventorySheetGeometry.BottomPadding));
                Check(InventorySheetGeometry.ScrollOffset(0, content, h) == 0, "Open at top");
                Check(InventorySheetGeometry.ScrollOffset(-52, content, h) == 0, "Clamp negative scroll");
                Check(Math.Abs(InventorySheetGeometry.ScrollOffset(1e6f, content, h) - maxScroll) < .01f, "Clamp end");
                Check(Math.Abs(InventorySheetGeometry.ScrollOffset(maxScroll / 2, content, h) - maxScroll / 2) < .01f,
                    "Preserve an in-range scroll offset");
                previousHeight = h;
            }
        }
        foreach (float size in new[] {float.NaN, float.PositiveInfinity, float.NegativeInfinity, -10f})
        {
            Check(InventorySheetGeometry.SanitizeContent(size) == 0, "Invalid content discarded");
            Check(InventorySheetGeometry.PanelHeight(size, 100) > 0, "Safe fallback height");
        }
        Check(!InventorySheetGeometry.ShouldDismiss(0, 1400, 1200), "No dismissal without travel");
        Check(!InventorySheetGeometry.ShouldDismiss(25, 2000, 1200), "Small gesture stays open");
        Check(!InventorySheetGeometry.ShouldDismiss(100, 100, 1200), "Short slow drag snaps back");
        Check(InventorySheetGeometry.ShouldDismiss(230, 100, 1200), "Long drag dismisses");
        Check(InventorySheetGeometry.ShouldDismiss(50, 900, 1200), "Fast downward flick dismisses");
        Check(!InventorySheetGeometry.ShouldDismiss(50, 700, 1200), "Slow flick snaps back");
        for (int offset = 0; offset <= 2000; offset += 7)
        {
            for (int downward = -100; downward <= 500; downward += 3)
            {
                float excess = InventorySheetGeometry.UnconsumedDownwardDrag(downward, offset);
                Check(excess >= 0f && excess <= Math.Max(0, downward), "Only downward motion transfers");
                Check(excess == Math.Max(0, downward - offset), "Scroll consumes motion before the top edge");
                if (downward <= offset) Check(excess == 0f, "No sheet drag while scrolling toward top");
            }
        }
        Check(InventorySheetGeometry.UnconsumedDownwardDrag(50, 20) == 30, "Mid-gesture top edge handoff");
        Check(InventorySheetGeometry.UnconsumedDownwardDrag(50, 0) == 50, "Drag from top transfers everything");
        Check(InventorySheetGeometry.UnconsumedDownwardDrag(-50, 0) == 0, "Upward drag remains scroll");
        Check(InventorySheetGeometry.UnconsumedDownwardDrag(float.NaN, 0) == 0, "Invalid pointer movement ignored");
        Console.WriteLine($"Inventory bottom sheet geometry checks passed: {checks}");
    }
}
