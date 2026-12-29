# Inventory sheet verification

Run `dotnet run --project Tests/InventoryBottomSheet/InventoryBottomSheet.csproj` for pure height, scroll clamp and dismissal threshold rules.

Unity/device acceptance (portrait, including iPhone XS or similarly small device; retain normal save):
- Equipment: list uses the freed bottom area. Scroll page 2, tap a long-name/many-options equipment row. Sheet enters from bottom, dim area blocks list, short and long details yield different card heights, all text and controls can be reached by scrolling. A header drag, backdrop tap and close button each dismiss without changing gear. Compare and cancel, equip/unequip, protect or sell via the existing confirmation, then return to the previous list page and nearby row. Test the final item on the last page, monster owner and blacksmith-only enhancement. Bulk selection still selects, not opens.
- Monster: long name/title, stats/IV, resistance, inherited skills, equipment, farm/party, nickname, family tree, comparison and sale confirmation; controls and wrapping remain readable. Test read-only breeding preview, switching compared monsters and opening/closing equipment/skill settings on top. The top dialog receives input; underlying sheet must not dismiss.
- Text size remains fixed while text wraps and rows grow. Check both inventories' filter dropdowns, paging/bulk controls and long labels; confirm first to last row is reachable. Check safe area and no overlap on a compact screen. Player build and real-device frame timing remain separate from static tests.
