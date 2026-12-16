# Pick Block

Middle-click a placed object to move a matching stack from your backpack into the currently selected
toolbar slot. The displaced item swaps into that stack's old backpack slot. No items are spawned,
copied, consumed or taken from the placed target.

- **Middle mouse:** pick the placeable object under the cursor.
- **F7:** switch between BackpackOnly and KnownChests. The choice is saved immediately.
- **Generic Mod Config Menu → Pick Block:** enable/disable, select mode and rebind both keys.

Supported targets: placed machines, chests, fences, gates, flooring/paths and furniture. This does not
pick map artwork, buildings, crops or trees. Matching uses the game's qualified item ID. If several
matching stacks exist, the first stack is chosen; its quality, mod data and contents are preserved.

KnownChests checks your backpack first, then placed chests in locations recorded in your farmer's
visited-location list (including the current location). It searches the current location first. It
does not reveal locked/unvisited areas, search refrigerators, furniture storage or nested/carried
chests. This is this mod's definition of "known", not Better Chests' search-menu index.

When Better Chests is loaded, its API supplies each chest's storage inventory and mutex. Without it,
the vanilla per-player chest inventory is used. Better Chests is optional; this mod does not bypass
its missing FauxCore dependency or claim that it is loaded. Better Chests' crafting/stashing range
settings are not used to restrict the explicitly selected world-wide KnownChests mode.

Chest transfers request a network mutex, skip busy chests and recheck the selected item and chest
before moving anything. The old selected item is kept in an empty backpack slot. If the backpack is
full and the selected slot is occupied, the retrieval is refused. Nothing is deposited into the chest.

The hotkey is inactive in menus, events and while using a tool. BackpackOnly is the default.

Install PickBlock.dll and manifest.json in Mods/PickBlock, then restart SMAPI. config.json is generated
on first launch; the supplied installation uses MouseMiddle, F7 and BackpackOnly. Removing this mod
does not affect saves. It does not require changes to SVE, Frontier Farm or Better Chests.

Validation: `dotnet build PickBlock/PickBlock.csproj` and
`dotnet run --project tests/PickBlock/PickBlock.Tests.csproj`.
Headless tests cover inventory transactions and conservation, not in-game input, Better Chests API
proxying or multiplayer timing; those still require a gameplay smoke test.
