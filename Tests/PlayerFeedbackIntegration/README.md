# Player feedback integration (2026-12-29)

Base: b520005cead02045572d08fc3c372fef410bc041

## Integrated verification
- Actual Unity 6000.1.17f1 project references, source overlay (no changes to developer checkout): Roslyn semantic diagnostics Editor 304 sources / 476 references, Android player symbol pass 247 sources / 476 references; 0 errors for both. Compiling editor and runtime sources together is a diagnostic check, not a Unity build.
- Per-feature model/source checks: field egg 272,839; field settings 856,887; visual 84,038; skill/upgrade 202,121; inventory 192,771. Catalogue actual C# helper checks 38,441 (786 species). Native Unity Play Mode and physical devices have not been tested. In-memory execution of the new standalone egg C# test was blocked by Windows security software; the source is included for normal local test execution.
- See Tests/FieldEggRules, Tests/FieldSettings, Tests/VisualFeedback, Tests/MaxUpgradeBatch, Tests/InventoryFeedback, Tests/EncyclopediaFeedback.

## Smoke test on a disposable save
1. Cold launch, open the village HUD and enter MAP_001; confirm HP/MP/attack speed gauges at exact MAX and while partially filled, on a small iPhone and Android.
2. Explore field for egg and treasure chest. Open each independently; verify egg species stage within ±2 and no super-special/raid. Egg is deliberately protected from automatic sale. Save/relaunch; no second egg for 30 min after claim. Move through a field exit before taking an egg and check relocation. At stages with no eligible special species the egg falls back to normal. Special pool is nominal 5% when available.
3. Activate a map altar. Test per-species Stop, Initial, Earned, and custom, including active bell and a map change; already spawned enemies are not deleted. Restore automatic and verify purchased level preserved. Raid reception switch off, win and retry: medals/progression persist but baby not granted; switch on restores reward. Save/reload.
4. Open monster/title encyclopedias from fresh and progressed saves. Confirm unrevealed monster art/name masked on title entries while title sale selection remains available. Confirm MON_30014 (雷羽グリピィ) full sprite on acquired title and in battle. Combine type and category filters. 
5. Open monster inventory mid-combat, scroll a page, receive a new monster and a filtered-out/auto-sold monster; active dragging should not jump. Exercise custom top/lower percentage and numeric <=/>= including exact boundary and no match. Compare total IV to sum of eleven attributes.
6. Filter equipment by monster/dungeon material acquisition option total (including 0) and sort. Preview sale; leave locked, favorite and equipped items untouched. Confirm sale only of previewed, still matching records. Test on disposable save only.
7. Toggle compact skill list, favorite/learned filters; choose detailed/upgrade or 設定; confirm no slot is changed until explicit registration. Check MAX for all altar / dungeon / equipment upgrades, at cap, insufficient funds, nearly sufficient and multiple-level funding; verify displayed cost equals exact deduction. Dungeon purchased/applied levels remain separate.
8. Select a skin from acquired species in monster detail. Verify original species/stats/breeding stay unchanged, field and subsequent farm raid sprites reflect chosen skin, reset and reload save. Walk right/left with party monsters and verify they retain the source sprite orientation, with no change to physics or attack aim.
9. Test repeated cold start and village exit on iPhone XS; prior low-memory warning is not evidence of a complete crash fix. No store version or app IDs changed by this PR.
