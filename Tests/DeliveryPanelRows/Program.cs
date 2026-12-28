using System;
using System.Collections.Generic;
using System.Linq;
using MixMaster.UI;

public static class DeliveryPanelRowsTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        checks++;
    }

    private static FrameSlicedRowWork Plan(int first, int count, List<int> rendered) =>
        new FrameSlicedRowWork(Enumerable.Range(first, count)
            .Select(id => (Action)(() => rendered.Add(id))).ToList());

    public static void Main()
    {
        // Seven material-region pages cover exactly 61 regions, including a partial last page.
        var rendered = new List<int>();
        for (int page = 0; page < 7; page++)
        {
            int first = 1 + page * 10, count = Math.Min(10, 62 - first);
            var plan = Plan(first, count, rendered);
            int rows = rendered.Count;
            while (plan.TryRenderNext())
            {
                rows++;
                Check(rendered.Count == rows, "At most one row per frame");
            }
            Check(!plan.TryRenderNext(), "Completed page cannot repeat");
        }
        Check(rendered.SequenceEqual(Enumerable.Range(1, 61)), "All regions exactly once");

        // Check cancellation at every position, including before the first frame and after completion.
        for (int count = 0; count <= 10; count++)
        for (int close = 0; close <= count; close++)
        {
            rendered.Clear();
            var oldPlan = Plan(100, count, rendered);
            for (int frame = 0; frame < close; frame++) Check(oldPlan.TryRenderNext(), "Old row");
            oldPlan.Cancel();
            for (int i = 0; i < 20; i++) Check(!oldPlan.TryRenderNext(), "No row after cancellation");
            var reopened = Plan(1, count, rendered);
            int began = rendered.Count;
            while (reopened.TryRenderNext()) Check(rendered.Count == ++began, "Reopened frame");
            Check(rendered.SequenceEqual(Enumerable.Range(100, close).Concat(Enumerable.Range(1, count))),
                "No stale rows from prior page");
        }

        // A bad row can be caught by the caller and the remainder cancelled.
        var failure = new FrameSlicedRowWork(new List<Action> { () => throw new InvalidOperationException(),
            () => throw new Exception("Must not run") });
        try { failure.TryRenderNext(); throw new Exception("Expected row failure"); }
        catch (InvalidOperationException) { failure.Cancel(); }
        Check(!failure.TryRenderNext(), "Failed page stops");

        Console.WriteLine($"Delivery row checks passed: {checks}");
    }
}
