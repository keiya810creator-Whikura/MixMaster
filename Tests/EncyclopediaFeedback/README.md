# Encyclopedia feedback regression checks

Run `pwsh -NoProfile -File Tests/EncyclopediaFeedback/Check.ps1` on Windows. The script compiles the exact pure title-portrait, title-name and attack-type helpers using lightweight stand-ins for Unity assets and the current monster CSV. It does not launch Unity or change saves.

Manual Unity/phone verification (disposable save):

- On an early save, open the title encyclopedia. All title names and modifiers, detail taps and long-press auto-sale remain available. Unrevealed source portraits show the generic unknown portrait; details say 未公開のモンスター rather than the species name.
- Defeat or acquire a source species (or discover its recipe), then return to the title encyclopedia. Its real sprite and name appear under the same unlock rule as the monster encyclopedia. Existing title auto-sale flags are unchanged. A known title with multiple origins displays the first revealed valid portrait, revealed names and an undisclosed-origin message if necessary.
- Verify TITLE_30014 (雷雲を追う雛翼, source MON_30014 雷羽グリピィ) after discovery. It uses 30014_1, 245×207, not the stray 11×20 slice 30014_0. CSV re-import must preserve intended custom icons and choose the primary sprite for multiple-sliced monster textures.
- Monster encyclopedia: confirm all categories combine with all/近接攻撃/遠隔攻撃 tabs; undiscovered entries must not expose names, sprites or attack type, and do not appear under a type filter. Known entries display the type in the cell and the details. Changing tabs and sort updates the same virtualized grid without enabling locked cells or changing stored sale rules.
- Acquire an additional species while a type filter is active; the newly disclosed result appears and existing scrolling is not forcibly reset. Verify orientation/safe-area changes and the smallest supported phone; the type band and name do not overlap or cover portrait.
- Verify material/equipment/title grid cell reuse has no stray attack-type label.
