# MAX upgrade and compact Skill List

Run the engine-independent budget tests with `dotnet run --project Tests/MaxUpgradeBatch` (requires .NET 8).

Unity/phone acceptance checks:
- Altar: open one monster card, compare +1 and MAX with partial stock/exact stock/full cap. Each MAX buys the affordable count shown and consumes exactly the displayed material total; the other upgrade and unrelated map stay unchanged.
- Dungeon: check title-rate and every upgrade category (including Lv1000 and one-level cap). Compare purchased and applied values: if applied matched purchased, advance together; otherwise preserve the lower applied value. Existing applied MAX is distinct from purchased MAX.
- Equipment: open an unequipped/equipped piece, test gold-limited and each of six material-limited cases, exact affordability and +50 cap. Ensure cost matches repeated singles and persisted values survive reopening. Reforge still has its original confirmation and is not batched.
- On all panels, cancel an active hold by leaving the button or tapping MAX; no extra +1 and no duplicate purchase occurs. Check layout on small safe-area devices and with long cost numbers.
- Skill list: toggle 簡易表示, combine learned/favorites/category filters, expand individual rows to show exact details and +1/+10/+最大. Select "設定" on a learned skill; it returns to the settings screen with the skill selected, but does not register it automatically. Reopen/unlearned rows, switch owners; no hold or settings click should redirect to a different skill. Turn off compact mode to restore the original cards.
- Closing any screen or switching item/owner must not perform additional purchases.
