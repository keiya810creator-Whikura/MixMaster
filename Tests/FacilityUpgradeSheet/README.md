# Facility upgrade bottom sheets

The altar and dungeon entrance opt into the existing InventoryBottomSheet. The delivery shop's inline accordion is unchanged. Each facility owns one reusable modal; it displays the selected card's authored controls (not duplicate purchase listeners). The map, upgrade rules, and save format do not change.

## Unity/device smoke test
1. Open the activation altar on a field. The monster rows display name, sprite, current spawn interval and recruitment rate. Tap one row; only its detail sheet opens, leaving the list position unchanged.
2. Use single upgrade, long press, and MAX for both upgrades. Check material count, purchased levels, costs and list summary. Check insufficient materials and max level. Close the sheet while a hold is active, then select a different monster; verify no stray purchase.
3. In the selected monster sheet, use Stop, Initial, As upgraded, and drag the custom respawn value. Confirm a draft does not apply until Apply; presets apply immediately. Check the committed list summary, close/reopen, and map change. Existing enemies and purchased levels must remain unchanged by setting changes.
4. Close via the dark backdrop, Close, downward swipe from the top of the content, and left-edge back. Each gesture dismisses only the sheet; a second back closes the facility. Scroll a tall sheet vertically and drag the slider without dismissing it.
5. Open the dungeon entrance. Verify the material summary and Challenge/Close remain outside the list. Tap title rate and every dungeon upgrade (including reforge research), use purchase and purchase MAX, verify each category's current/next effect and applied-level min/minus/plus/MAX. Applied levels remain bounded by purchased level.
6. Close, re-open, and switch maps. No stale sheet or map cross-purchase. Confirm all changes persist on save/reopen and Challenge opens the selected map's dungeon. Open delivery; its material card still expands inline.
7. Check a small portrait device and tall phone: all labels/buttons fit or wrap, sheet is within the safe area, the final control is reachable by scroll, and the list/challenge button cannot receive taps through the scrim.

## Validation
C# semantic diagnostics used the checked-out Unity 6000.1.17f1 project and actual package references (Editor + runtime and Android-player conditional compile, no writes to local checkout). Actual Unity rendering, gesture behavior, and device save round-trip remain to be checked.
