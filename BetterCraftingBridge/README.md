# Better Crafting Bridge

Fixes two crashes between Better Crafting 2.18.0, Better Game Menu 1.0.1 and Walk of Life - Rebirth 1.5.0-Beta5. Each one repeats on every update while the menu is open.

- **Opening the crafting tab** (`NullReferenceException` in `BetterCraftingPagePerformHoverActionPostfix`): Better Crafting's `GetActiveMenu()` API only checks the vanilla `GameMenu`. Better Game Menu replaces that menu, so the API returns null and Walk of Life uses the result without checking it. The bridge makes the API find the page.
- **Opening the bulk crafting window** (`Hovered Recipe was null!`): Walk of Life expects a hovered recipe whenever one is active. The bridge skips its hover code when nothing is hovered.

All three mods are optional; each fix applies only when the mods it needs are loaded. It adds no items or save data, so it can be removed at any time. Remove it once the original mods fix these bugs.
