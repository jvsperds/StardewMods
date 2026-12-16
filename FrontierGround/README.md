# Frontier Ground 1.1
Six decorative flooring recipes, unlocked on save load. One Stone or Fiber crafts four pieces. IDs from 1.0 are retained, so existing placed tiles update visually after restart.

Styles: Stone over Dirt, Open Stone Paving, Green Groundcover, Dark Green Groundcover, Meadow Groundcover, Dark Meadow Groundcover.

Connected areas use continuous fill with irregular grass fringes and concave/convex corners. Plain and meadow variants of the same shade join. Stone variations are stable by coordinate. Open paving uses explicit masks extracted from the original native stone art; colour changes cannot turn its dirt background opaque. Dark green is a darker version of the green ground palette.

Native connections inspect the current map's Back layer and known outdoors ground cells (including sandbox/map patches), without changing map assets. Grass can visually extend neighbouring native ground borders. This supports known outdoors grass and stone cells; unrelated cliffs, foliage, other tilesheets, and other flooring are not classified as ground. Arbitrary recolours that relocate artwork need updated masks.

Right-click Open Stone Paving onto a grass groundcover tile to combine them, or right-click groundcover onto open paving. Both items are consumed normally; the underlay is saved in standard flooring modData. Removing the combined tile with normal flooring tools returns both items. Existing single-layer paving has no remembered underlay; add one manually if desired. Native painted grass already shows through without an underlay item.

Building placement follows normal game flooring rules; no building material refunds. Grass is decorative and does not feed animals. No quests or map files are altered.

Build and offline pixel/layering checks pass. Live map connections, controller input and multiplayer still need in-game QC. Restart after updating. Remove placed tiles and stored items before uninstalling, since custom IDs would otherwise be missing.

## 1.2
All four green/meadow shades now connect as one family. Adds Frontier Dirt (ID _6), three dirt textures and 24 stable orientations. Native flower accents occur sparsely on plain grass and more often in meadows. Existing IDs and saved underlays are retained. Dirt can also be used under open paving. Offline checks cover 43,008 style/mask/variation combinations and both layering orders.


## 1.3
Replaces generated tuft marks and flower cutouts with complete native ground tiles: 175 (base), 151 (flowers), 254/255/256/325 (grass detail). Patterns retain their original orientation. Dark styles tint those same designs. Connection-edge masks still shape the outer border; fully connected light interiors match the source tiles pixel-for-pixel. Seasonal/recolour artwork is read from the live tilesheet.


## 1.3.1
Preserves native orientation for all artwork, including stone shadows. Stone variation uses the three original source tiles without rotation or mirroring.


## 1.3.2
Adds a short downward contact shadow along exposed grass contours. Connected interiors and native decorative pixels are unchanged; no shadow is added to stone or dirt styles.


## 1.3.3
Corrects the shadow fix: removes the added grass contact shadow from 1.3.2. Frontier Dirt now preserves the original painted native grass-border shadow over the dirt tile. Fixed source-pixel masks select native shadow pixels, and colours come from the currently loaded seasonal tilesheet. No additional shadow is invented.


## 1.3.4
Fixes newly created grass-to-dirt boundaries, not just shadows already baked into the original map tile. The compositor checks the visible native/placed grass above each dirt pixel, selects shades from the native tile201 shadow profile, and suppresses obsolete baked shadows when dirt replaces the grass that cast them. Cached output includes current and northern cell snapshots. Native island-sheet grass tile 305 is supported explicitly. Painted shadow pixels are reused only while their original grass contour remains exposed. No map or save edits are needed.

Run tests/FrontierGround for boundary regressions. tools/FrontierGroundMapQc takes an SVE source checkout, installed Mods folder, and output folder. It renders the real standard/sandbox ground maps with explicit test dirt placements; buildings and shaders are omitted. Original art is loaded locally and not redistributed.

Shadow visibility uses a separate mask table from native grass connections. The original 64 connection masks remain unchanged; small grass fragments in mostly-dirt tiles are considered only when reconstructing shadows. Island-sheet grass tile305 uses an internal semantic ID, not an outdoors-atlas index or a JSON key.

