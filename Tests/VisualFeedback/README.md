# Visual Feedback — manual checks

This change is additive and backward-compatible; the previous save does not contain `skinMonsterId`, which means original appearance. Cosmetic choices are only made from the acquisition history, exclude unknown/unavailable sprites, and do not change the individual's original species, attack type, stats, equipment, skills, breeding, or title. No duplicate monster is granted or consumed. It applies to field and farm raid actors when created by PartyFieldSpawner, and to the field party portrait. The inventory list keeps the original species identity.

## Device and Unity checks (not yet run)

- On iPhone XS, including the narrow safe area, HP/MP/attack speed sliders show matching fill/background bounds. At 100% no empty-color sliver. At 0%, 25%, 50% and 99%, the empty region is still present. Check hero and party/world HP/attack gauge and the EXP slider as well. Rotate/resize editor Game view and verify partial lengths are correct. An attack gauge still resets after the strike.
- From monster inventory, open detail (owned individual). Tap 外見を変更, search by species name/ID, go next/previous, choose an acquired different species. Only six rows are rendered, no extra prefabs. The detail portrait and active party sprite change immediately, HP/MP and cooldown stay the same. Verify original name/type/skill/attack range unchanged; other individuals of same species unaffected.
- Reopen details and return to village/field, save and restart, then confirm the appearance persists. Use 元の外見に戻す and verify restoration persists through restart. Legacy save without skin stays original. Read-only breeding preview cannot edit a skin.
- Walk right/left/up/down with the party. Static party sprites flip horizontally according to movement direction; vertical-only motion retains the last side. Attack lunge keeps its attack facing. Physics, HUD, range and sword transforms unchanged. Inspect farm raid movement too.
