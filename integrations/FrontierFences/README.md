# Interactive Frontier fences

Set `UseInteractiveFences` to `true` in `[CP] Frontier Farm/config.json`.
This requires the matching rebuilt SVE code component, not just the updated content pack.

The final farm map is converted after Content Patcher applies layout options. Its wooden rail and picket
fence tiles become ordinary wood fence objects (item 322), using the game's fence textures, connections,
health, repair and decay. Fence texture replacements therefore apply normally. Mods which only style
hardwood or stone fences won't style these wooden fences. Gates can attach to them like crafted fences.
The conversion does not add gates to existing gaps; place gates yourself.

Only recognised wooden fence artwork is converted. Cliffs, bridges, retaining walls, buildings and quest
barriers remain map tiles. The ground layer and path spawn markers are preserved. Removed fence sections
in the smaller-backyard, eastern-fence-removal and sandbox layouts aren't seeded.

The host seeds each footprint once and records it in the farm's saved mod data. Removed or deteriorated
fences do not respawn on subsequent days or loads. Existing objects, crops/terrain and buildings are not
overwritten; those footprints are recorded as skipped. All multiplayer players need the updated code
and the same Frontier setting for consistent map visuals and collision.

Back up the save before first enabling this option. Disabling it later restores the decorative map
fences but does not delete saved fence objects or conversion markers; restore the backup to undo the
conversion fully. A no-decay mod setting (e.g. CJB durable fences) still prevents normal deterioration.

Validation: build the SVE project with `-p:EnableModDeploy=false -p:EnableModZip=false`. Run
`dotnet run --project tests/FrontierFences -- "<repository root>"` for map conversion checks (.NET 11 SDK).
Actual gameplay, save/reload, gate placement and multiplayer still need an in-game smoke test.

## Public repository layout
These two C# files are source integrations for the SVE code project. They are not a compiled standalone mod. Include them in SVE's code project, call InteractiveFrontierFences.Enable(helper) from its entry point, and opt the two supported maps in with the SVE.InteractiveFrontierFences map property. Original map assets and the full SVE source are intentionally not included here. Do not install this folder into Mods.


The accompanying FrontierFarm-content.patch adds the config option and opt-in map property to the original Frontier content pack. Apply it to a compatible SVE source checkout; do not replace the entire content.json with this patch file.

