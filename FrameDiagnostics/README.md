# Frame Diagnostics

Records frame hitches during play and what happened in each one, so stutter can be traced to a cause before any optimiser is built.

Install `FrameDiagnostics.dll` and `manifest.json` in `Mods/FrameDiagnostics`, then restart SMAPI.

For each frame over the threshold (default 33 ms, two dropped frames at 60 FPS) it records:

- time split into game update, draw, and other (present/vsync/GPU wait)
- assets loaded from disk during that frame, with load time (including Content Patcher edits)
- assets invalidated by mods (these reload on next use)
- garbage collections, warps, in-game time changes, location, tile, and whether you were walking

Output goes to `Mods/FrameDiagnostics/logs/<session>/`:

- `summary.txt`: hitches by cause and location, slowest assets, most-invalidated assets, worst hitches (rewritten every minute, on save, and on return to title)
- `hitches.csv`: one row per hitch
- `asset-loads.csv`: every asset loaded during play

Hitches are also written to the SMAPI log at TRACE level. Loading screens, the overnight save, and time while the window is unfocused are ignored.

Console commands: `frame_report` (write and print the summary), `frame_threshold <ms>`.
