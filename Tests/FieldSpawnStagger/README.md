# Field spawn stagger

Run from repository root with `dotnet run --project Tests/FieldSpawnStagger`.
Tests compile the actual production FIFO budget, exercise MAP_001's 11×5 initial
enemy slots, arbitrary Update ordering, partial grants, cancellation, play-session
reset, and continuously ready instant-respawn spawners.

Unity device smoke test (not replaced by the standalone checks):
- From a fresh disposable save, exit the village into MAP_001. All 55 initial
  enemies should appear, no more than five automatic field enemies per frame.
- Exit again before the first fill completes, return from another map, and
  repeat. No previous-map enemies or pending spawn requests should persist.
- Kill some enemies during a partial batch; the original pending slots finish
  without immediately refilling killed ones, then the configured delay applies.
- Check altar delay/disabled/instant settings and the three-second arrival grace.
  Dungeon spawner and giant/drop logic are unchanged.

The frame budget is a count, not a measured millisecond limit. Measure transition
frame time and memory on the affected device; these rules alone do not prove a
crash is resolved.
