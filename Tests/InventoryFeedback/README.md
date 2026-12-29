# Inventory feedback checks

The new condition button in 詳細条件 is independent of existing quick chips, stat/rarity filters and acquisition auto-sell. A blank/default condition has no effect. The numeric keypad supports exact integer values (including large long stats), decimals to two places and negative resistance thresholds. Rank filter uses the chosen 1–100 percent cutoff, including all tied monsters at the boundary. Existing fixed 50% and 75% options remain available.

Model checks: from the repository root run `node Tests/InventoryFeedback/model.mjs`. The model covers numeric/rank boundaries, option sums, page-ID comparison and filtered-sale snapshot invariants. It is not a substitute for device testing.

## Unity/iPhone checks (not run in the model)

1. Open モンスター → 詳細条件. Set 攻撃力 (actual status) 100 以下. Check exactly 100 included; 101 excluded. Switch IV display: same numeric results. Set レベル 5 以下, test 5/6. Cancel/backdrop/swipe leaves previous applied condition. Reset filters removes numeric and restores 25%. Confirm that individual values can be summed/displayed/sorted independently of ◆.
2. Choose stat ranking 上位25%, change custom percentage to 10, 100, 1 and a tied boundary. Repeat 下位. Existing 50%, 75%, zero/non-zero selections and all chips still work.
3. In battle, scroll halfway down page 2 of monster inventory, capture a matching monster (including sort-by-arrival and non-arrival sort), then a filtered-out and auto-sold monster. Matching capture preserves first visible logical row as far as the page boundary permits; excluded capture must not rebind visible rows or stop scroll inertia. Capture while finger is dragging, release, and verify deferred reconciliation. Test detail selection and bulk marks still refer to exact record IDs.
4. Open 装備 → 詳細条件. Sort both モンスター素材獲得量 and ダンジョン固有素材獲得量 ascending and descending. Verify 0 (no option), 50, 51, 200; sums of matching options only. Apply モンスター素材獲得量 50 以下; intersect rarity and protection chip conditions. Open まとめ操作 → 他の操作 → 絞り込み結果を一括売却. Only preview IDs that remain in the filtered set and pass manager protection checks may be sold; a newly dropped item is not added to a prior confirmation. In a disposable test save confirm locked, favorite and equipped items remain. Cancel and reset should not sell anything. Acquisition auto-sell rules and drop rates unchanged.
5. Small-device layout: confirm the detailed button opens a scrollable bottom sheet, long metric captions fit, keypad Apply does not act with empty/invalid values, dismiss works, and closing either inventory hides its picker.

Session-only view preferences, no save migration.
