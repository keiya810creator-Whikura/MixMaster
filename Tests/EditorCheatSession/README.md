# Editor-only developer commands

Play mode: Hierarchy → DontDestroyOnLoad → _GameManagers → TestModeManager. Select individual checks in Inspector; no master checkbox required. The old offline reward test group remains independent.

- All altar levels: all non-town map definitions; duplicate species ignored; both per-monster upgrade caps and map-wide title cap. No material cost; existing post-MAX respawn toggle is retained.
- One real enemy kill: protagonist, current combat party and active farm reach level 9999. Normal level growth and earned SP apply once. Stored/other-farm monsters, training and raid-reward-only targets are excluded. No fabricated EXP is recorded.
- All dungeon upgrade levels: purchased and applied values at their actual caps, starting with the next dungeon entry.
- Guaranteed drops: monster body, at least one eligible material, and the normal-enemy dungeon equipment chance. Existing pickup and auto-sale rules, title/IV rolls and fixed boss rewards stay unchanged.
- Encyclopedia: monster/gear acquisition history becomes complete, without creating physical copies or claiming rewards. Actual monster defeat history and first-defeat guarantee remain intact. Titles are already browsable.
- All currently imported MaterialSO assets under Assets/Data/Materials: each 999,999. Bulk grant is not recorded as hunting/offline income.

Flags start OFF. Max altar/dungeon, encyclopedia and materials apply once per OFF→ON after save load. Kill and drop flags are checked for each eligible defeat or roll. Values that have already changed do not roll back when unchecked. A Play session that has enabled any new flag simulates saving in memory, without touching ordinary JSON, backup, legacy PlayerPrefs or delete-save. Stop Play to return to ordinary save; before first activation, normal play saves normally. No developer effects in non-Editor builds. The old offline-reward test retains its existing Editor behavior.

`dotnet run --project Tests/EditorCheatSession` checks all 64 flag combinations, all ordered transitions, readiness gating, edge-triggering, and the session save-protection latch.

## Unity acceptance
Use a disposable save/backup. Test each checkbox separately, then all together. Check all 61 regions' altar and dungeon limits, first and last material, monster/acquisition history counts, hero/party/farm level/SP. Turn OFF the permanent flags and re-enable to verify one-shot behavior; toggle guaranteed drops between kills. Inspect the normal save and backup timestamps before and after cheating/stop Play. Verify Unity Editor Inspector, mobile Player build without UNITY_EDITOR, and a normal save load after Play ends. No app-player tests should require enabling development cheats.
