# Earthy Frontier Extension

A local SMAPI palette extension for DaisyNiko's Earthy Recolour, Frontier Farm and Tractor Mod.
It preserves the existing sprite geometry, transparency, dimensions, animation frames and gameplay.
No maps, collision, quest conditions, save data or building definitions are edited.

## Coverage

- Farm building textures loaded from `Buildings/`, including the farmhouse, cabins, all barn/coop
  upgrades, greenhouse, stable, shed upgrades, silo, mill, well, fish pond, obelisks, clock and huts.
- Tractor Mod's public Tractor and Garage textures. Painting masks and toolbar/buff icons are excluded.
- Seasonal shared atlas cells referenced by Frontier's standard/sandbox maps, map patches and added
  locations, including wooden plank bridge tiles. Shared cells can also affect scenery outside Frontier.
- Suspension bridge sprites, using exact palette replacements only.

Existing hand-authored Earthy SVE regions on shared atlases are excluded. Pet bowls and shipping bins
already covered by Earthy are excluded from the building pass. Unused atlas cells, NPC sprites, UI,
lighting masks and mist/shadow sheets are not blanket-tinted.

Exact replacements are learned from aligned vanilla/SVE and installed Earthy textures, requiring
at least 8 matching pixels and 70% agreement. Map/bridge textures use exact replacements only; a
conservative palette may leave unmatched colours untouched. Farm buildings get the full Earthy tone
for unmatched colours (see the FarmerBeans section below for how it is measured); set `FullEarthyTone`
to false to return them to the older, lighter warm/desaturated fallback. The tractor always uses that
lighter fallback, which preserves neutral metal, white snow and dark outlines. This is an approximation of Earthy's palette, not official DaisyNiko artwork.


### FarmerBeans' Premium Farm Buildings for SVE

When FarmerBeans' Premium Farm Buildings for SVE (`FarmerBeans.PremBuildingsCP`) is installed and
`FarmerBeansBuildings` is true (default), its Premium Coop, Premium Barn and Winery textures, plus the
Grandpa's Shed area it redraws on each seasonal `z_extras` sheet (pixels 0,1344 to 160,1696), get the
full Earthy tone even when `FullEarthyTone` is false. Exact Earthy replacements apply first; every other
colour gets Earthy's measured shift in OKLCh, taken from the learned palette pairs: per-hue chroma ratio
(about 0.5 to 0.7), darkening that grows with lightness (about -0.03 to -0.11 L), olive-leaning hue drift
for greens and yellows, and a faint olive cast on neutrals. Roofs, walls, trim and foliage are all covered.
This works on whatever FarmerBeans style/season is loaded, so no FarmerBeans artwork is copied or
redistributed. Set `FarmerBeansBuildings` to false to return to the generic pass.

## Installation and rollback

Copy the built DLL, `manifest.json` and `palette.json` into `Mods/EarthyFrontierExtension/`.
Restart SMAPI. Settings are in that folder's `config.json`: Enabled, FarmBuildings, Tractor,
FrontierTiles, PlankBridges, Minecarts, FarmerBeansBuildings and FullEarthyTone. Restart after changes. Disable Enabled or remove this one mod folder
to undo the extension; no save restoration is needed. Do not delete or revert the base Earthy packs.

Use `earthy_report` in SMAPI's console after visiting areas to list loaded textures and changed pixel
counts. Changes happen at asset load time and are cached; there is no per-frame recolouring.
Visual matching and coverage of every location/season still need in-game review. This is a first pass,
not a guarantee that every third-party building texture has been recoloured.

## Build and verify

`dotnet build EarthyExtension/EarthyExtension.csproj`

The palette builder requires Windows/.NET 11 and the existing Earthy SVE and Earthy Recolour files:

`dotnet run --project tools/EarthyPalette -- "<repo>" "<game Mods folder>"`

It regenerates the numeric palette and cell masks without modifying any source image. It also checks
alpha preservation, transparent pixels, existing palette stability and farmhouse/building/tractor
colour coverage. Its protected-region snapshot assumes the current Earthy SVE options are enabled.
Rebuild that snapshot if you change Earthy SVE's selected patches.

In this standalone repository, the palette generator's first argument is a separate SVE source checkout containing the original Frontier maps. Supply this repository's EarthyExtension/palette.json path as a third argument to write the regenerated lookup table here.

