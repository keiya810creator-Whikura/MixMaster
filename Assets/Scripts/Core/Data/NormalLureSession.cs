using System;

namespace MixMaster.Core
{
    /// <summary>One finite paid-for stack. No Unity time calls are needed
    /// here: the manager supplies monotonic runtime time / UTC when saving.</summary>
    internal readonly struct NormalLureSession
    {
        internal const int MaximumSeconds = 600;
        private readonly double allocated;
        private readonly double deadline;

        private NormalLureSession(double allocatedSeconds, double deadlineRealtime)
        {
            allocated = allocatedSeconds;
            deadline = deadlineRealtime;
        }

        internal double Remaining(double realtime) => Math.Max(0d, Math.Min(allocated, deadline - realtime));
        internal double Allocated(double realtime) => Remaining(realtime) > 0d ? allocated : 0d;
        internal bool Locked(double realtime) => Allocated(realtime) >= MaximumSeconds;

        internal static bool ValidDuration(double seconds) =>
            seconds > 0d && !double.IsNaN(seconds) && !double.IsInfinity(seconds);

        internal double Additional(double realtime, double requested) =>
            ValidDuration(requested) ? Math.Max(0d, Math.Min(requested, MaximumSeconds - Allocated(realtime))) : 0d;

        internal bool TryAdd(double realtime, double requested, out NormalLureSession next, out double added)
        {
            next = this;
            added = Additional(realtime, requested);
            if (added <= 0d) return false;
            double used = Allocated(realtime);
            double total = added >= MaximumSeconds - used ? MaximumSeconds : used + added;
            next = new NormalLureSession(total, realtime + Remaining(realtime) + added);
            return true;
        }

        internal void Capture(ConsumableSaveData data, double realtime, long utcTicks)
        {
            double remaining = Remaining(realtime);
            if (remaining <= 0d) return;
            data.normalLureAllocatedSeconds = Allocated(realtime);
            data.normalLureRemainingSeconds = remaining;
            data.normalLureSavedUtcTicks = utcTicks;
            long ticks = (long)Math.Ceiling(remaining * TimeSpan.TicksPerSecond);
            if (utcTicks > 0L && utcTicks <= DateTime.MaxValue.Ticks - ticks)
                data.normalLureDeadlineUtcTicks = utcTicks + ticks;
        }

        internal static NormalLureSession Restore(ConsumableSaveData data, double realtime, long utcTicks)
        {
            if (data == null) return default;
            double used = data.normalLureAllocatedSeconds;
            double remaining = data.normalLureRemainingSeconds;
            long savedAt = data.normalLureSavedUtcTicks;
            long endsAt = data.normalLureDeadlineUtcTicks;
            // Missing, corrupt or clock-rewound snapshots must not create
            // a fresh allowance or replenish consumed bells.
            if (!ValidDuration(used) || used > MaximumSeconds || !ValidDuration(remaining) ||
                remaining > used || savedAt <= 0L || utcTicks < savedAt ||
                endsAt <= utcTicks || endsAt > DateTime.MaxValue.Ticks ||
                endsAt - savedAt > (long)MaximumSeconds * TimeSpan.TicksPerSecond)
                return default;
            remaining = Math.Min(remaining, (endsAt - utcTicks) / (double)TimeSpan.TicksPerSecond);
            return remaining > 0d ? new NormalLureSession(used, realtime + remaining) : default;
        }
    }
}
