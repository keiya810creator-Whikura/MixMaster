using System;
using System.Collections.Generic;

namespace MixMaster.UI
{
    // One invocation performs at most one row binding; the caller yields between
    // invocations. Cancelled work can never bind stale rows after a close/page change.
    internal sealed class FrameSlicedRowWork
    {
        private readonly IReadOnlyList<Action> rows;
        private int next;
        public bool Cancelled { get; private set; }

        public FrameSlicedRowWork(IReadOnlyList<Action> rows)
        {
            this.rows = rows ?? throw new ArgumentNullException(nameof(rows));
        }

        public bool TryRenderNext()
        {
            if (Cancelled || next >= rows.Count) return false;
            rows[next++]();
            return true;
        }

        public void Cancel() => Cancelled = true;
    }
}
