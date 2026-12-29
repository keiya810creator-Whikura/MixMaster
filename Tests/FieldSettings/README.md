# Field spawn and farm raid reward settings

## Intended behaviors

- Each altar monster card has **出現速度設定** independent of its purchased altar Lv and material cost. The dial is a position, not a speed multiplier. 0 stops; 50 is the original MonsterSO delay; 100 uses the current upgraded timing. Positions 1–49 are slower than the original interval; 51–99 interpolate from the original interval toward the upgraded interval. The preview displays the delay in seconds. Drag to preview and tap 設定を反映する; presets apply immediately. No change to other monsters/maps.
- Existing saves have no configured setting, so use 100 (automatic). A setting of 0 cancels queued automatic spawns immediately, including the first wave on map re-entry. Existing living enemies are not destroyed by changing the setting. Their death does not schedule a spawn while stopped. No changes to bell targeting, dungeon spawners, or dungeon/raid monster acquisition.
- Raid reception's モンスター報酬：ON/OFF option is global across farms/tiers, default ON including old saves. It is sampled when the battle starts. A win always awards the original raid crystals and progression; OFF does not roll or acquire the baby and the result reports OFF. Training, loss, timeout and retreat grant no rewards as before.

## Numerical and source checks

Evaluated the corresponding interval model in JavaScript over 201 original delays, 21 automatic-delay ratios and dial positions 0–100. Verified endpoints, non-negative finite manual delay, monotonicity where automatic is faster, default/legacy records, map-entry and explicit-spawn guards, pending batch cancellation, and raid reward gating (856,887 assertions). This is not a Unity Play Mode or device test.

## Unity/device regression checklist

1. Open a field's altar, expand one monster card. Upgrade its spawn efficiency, press 初期 and observe original interval. Other species and the displayed purchased Lv must not change.
2. Press 停止 while several enemies and a pending spawn batch exist. Existing enemies remain, but defeated enemies do not return. Leave and re-enter this map: no new enemies of this species. Other species continue. Save, restart, verify stopped.
3. Choose a custom dial setting, confirm that dragging alone changes only the preview and that Apply updates the interval. Test 1, 50 and 99. The 強化どおり preset restores the live earned timing. Save/restart; other fields remain unaffected.
4. With the field bell active, verify that the bell only changes targeting, not the stopped/adjusted spawn controls. Enter a dungeon and verify room spawning is unchanged.
5. At the Farm Raid reception, check the toggle is readable between farm buttons and the status text. Choose OFF and win a raid: crystals and raid unlock progress remain exactly as before, no new monster, no baby icon. Retry, then return to reception, turn ON, win again: one baby is obtained and shown. Restart and re-open reception to confirm the option persisted. Loss, timeout and training still award nothing.
