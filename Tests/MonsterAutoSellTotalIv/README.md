# Monster IV-total auto-sale

Run the linked production policy test from the repository root: `dotnet run --project Tests/MonsterAutoSellTotalIv/MonsterAutoSellTotalIv.csproj`. It uses actual MonsterAutoSellRules and MonsterIndividualValues classes. Unity math/attribute types outside the policy are stubbed.

A newly acquired ordinary candidate is sold if the usual auto-sale toggle is ON AND (untitled override applies OR the old per-stat count is insufficient OR the extra total toggle is ON and the 11-field total is at most the entered threshold). Equality is included. Encyclopedia priority still bypasses the ordinary toggle; acquisition bypass and validated sale protections still run as before. The total rule defaults OFF on new and older saves. No owned-collection scan or retroactive sale.

## Device/Play Mode checks (disposable save)

1. Open Monster inventory → 自動売却設定. Existing rule still works (e.g. 90以上が1か所以上 preserves a record with one IV=100). Open the new 個体値合計 row. Toggle ON, choose total 900 via slider/step controls, cancel/backdrop/swipe away: previous state unchanged. Apply explicitly; verify summary is ON/900. Set 0 and 1100 exactly, observe the latter warning.
2. With ordinary ON, original count requirement satisfied and total 899/900 => sell; 901 => keep. Failing original count still sells even if total is 901. Titled individuals are not exempt from IV conditions. Untitled override unchanged. Turn additional rule OFF: old result restored.
3. Ordinary OFF with additional ON does not sell by IV total. Encyclopedia species/title targets remain independent. Direct acquisition bypass (starter, breeding, egg, guaranteed rewards) and existing sale protection are unchanged. No existing owned record disappears from changing options.
4. Close/reopen, save/reload; flag and threshold persist. Load an older save missing both new fields: flag OFF, threshold 0, original rules preserved. Test equipment auto-sale dialog remains unchanged.
5. Confirm button fits beneath notice and above close on small iPhone and fallback-generated dialog, slider and +/- gestures remain usable in sheet, and close/backdrop/swipe discards unapplied input. No Unity device results are implied by the standalone policy test.
