# Dungeon equipment reward performance

Reward rolls, per-item options/levels, all acquired/sold copies, sale thresholds and return/retry persistence are unchanged. A result uses at most 20 reusable reward rows (including the danger-route material row); all entries can be inspected by changing pages.

- Run `node Tests/DungeonRewardPerformance/verify.js` for the page coverage and sale-equivalence model. This is not a benchmark or a Unity runtime test.
- The four changed C# files were applied in memory to the project's 218 C# sources and checked against 326 Unity references with Roslyn: zero semantic errors.
- Device check on a disposable save: clear with 0, 1, 20, 21, 100+ awards, a danger-route material reward, and mixed kept/explicitly auto-sold items. Verify counts, detail dialogs, options, material row, sale gold, encyclopedia acquisition, last page, and returning / retrying / reopening the save. Open a small result after a large one; paging controls disappear and the scroll area returns to full height.
- Check starter grants, lock/favorite, single and bulk sale, equipped item stat lookups, delivery success and rollback, and save restore. Test a timed offline sample during a reward claim; active recording keeps the per-gain gold notifications.
- Compare the same save and route on the affected low-end phone. Inspect result-opening frame time, memory, and reward generation/save duration separately. No device profiling or observed crash reproduction has yet been performed. The actual reward and save size still scale with the number of kept items; no reward cap was introduced.
