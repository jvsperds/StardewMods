# Stardew Mods

Custom SMAPI mods made for a Stardew Valley 1.6 playthrough with Stardew Valley Expanded, Frontier Farm and Earthy Recolour.

These are experimental projects developed and tested in one heavily modded save. Source is public for review and development; this repository does not claim Nexus-ready releases or universal compatibility.

| Project | Purpose | Status |
| --- | --- | --- |
| [Pick Block](PickBlock) | Middle-click a placed object to retrieve a matching item from your backpack or chests in visited locations. | In-game use; optional Better Chests adapter needs broader compatibility testing. |
| [Earthy Frontier Extension](EarthyExtension) | Palette compatibility for buildings, Frontier tiles, bridges, minecarts and Tractor Mod. | Visual coverage varies by recolour and mod configuration. |
| [Frontier Ground](FrontierGround) | Craftable native-style stone, dirt and connected green/meadow groundcover. | Active development; native edge/shadow integration needs further in-game QC. |
| [Frame Diagnostics](FrameDiagnostics) | Records frame hitches, asset loads, invalidations and GC correlations. | Optional diagnostic; retired from the author's active mod setup. |
| [Better Crafting Bridge](BetterCraftingBridge) | Fixes crafting menu crashes between Better Crafting, Better Game Menu and Walk of Life - Rebirth. | Built for specific mod versions; remove once fixed upstream. |
| [Interactive Frontier Fences](integrations/FrontierFences) | Converts known painted Frontier fences into normal fence objects. | SVE source integration, **not a standalone installable mod**. |

## Build

Install Stardew Valley, SMAPI and a .NET SDK that supports the project's target framework. The mods target .NET 6 and use Pathoschild's ModBuildConfig to find your local game assemblies. No game DLLs are included.

```powershell
./build.ps1
./build.ps1 -Package
```

The second command also writes separate installable ZIPs to `artifacts/`. Extract the desired mod folder into your game's `Mods` directory. Read each mod's README and manifest for required dependencies. Package generation is local only; it does not upload releases.

Meaningful headless checks are available for item transfers and diagnostics:

```powershell
dotnet run --project tests/PickBlock
dotnet run --project tests/FrameDiagnostics
dotnet run --project tests/FrontierGround
```

Back up saves before trying experimental mods. Frontier Ground adds custom item IDs; remove placed tiles, underlays and stored items before uninstalling it. Interactive fences create persistent save objects and markers; see its integration notes.

## Scope and credits

This repository contains custom source, generated numeric palette/opacity lookup data and documentation. It does not include save files, session logs, profiles, credentials, game assemblies, third-party mod binaries or original tilesheet PNGs. Configuration tweaks to other people's mods are not redistributed as our own mods.

- Stardew Valley and its original art: ConcernedApe.
- SMAPI / ModBuildConfig: Pathoschild and contributors.
- Stardew Valley Expanded / Frontier Farm: FlashShifter and contributors.
- Earthy Recolour: DaisyNiko; Earthy SVE compatibility artwork: SeaSea.
- Better Chests / FauxCore: LeFauxMatt.
- Tractor Mod, Chests Anywhere and Automate: Pathoschild.

Mods load artwork from the user's installed game and content packs. No ownership of those artists' work is claimed. See [NOTICE.md](NOTICE.md) and [LICENSE](LICENSE).

Public source hosting is separate from Nexus publication. Nexus pages, redistribution permissions, supported-version matrices and release QA have not yet been finalized.


For native-border visual regression tests on Windows: dotnet run --project tools/FrontierGroundMapQc -- <SVE-source-checkout> <installed-Mods-folder> <output-folder>. This loads local artwork and real standard/sandbox map ground, adds explicit test placements and produces before/after PNGs and report.json. It does not read or modify a save.
