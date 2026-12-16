using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Objects;

namespace StardewValleyExpanded;

/// <summary>Seeds native fence objects once per footprint, using the final Content Patcher map layout.</summary>
internal static class InteractiveFrontierFences
{
    private const string SeededPrefix = "FlashShifter.SVECode/FrontierFence/";
    private static readonly System.Collections.Generic.Dictionary<string, xTile.Map> LastSeededMaps = new();

    private static bool Supported(GameLocation location) => location is Farm || location?.Name == "Custom_FerngillRepublicFrontier";

    internal static void Enable(IModHelper helper)
    {
        helper.Events.Content.AssetRequested += (_, e) =>
        {
            if (e.NameWithoutLocale.IsEquivalentTo("Maps/Farm_FrontierFarm")
                || e.NameWithoutLocale.IsEquivalentTo("Maps/Custom_FerngillRepublicFrontier"))
                e.Edit(asset => FrontierFenceMap.Convert(asset.AsMap().Data), AssetEditPriority.Late);
        };
        helper.Events.GameLoop.SaveLoaded += (_, _) => SeedFences(Game1.getFarm());
        helper.Events.GameLoop.DayStarted += (_, _) => SeedFences(Game1.getFarm());
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => LastSeededMaps.Clear();
        helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) =>
        {
            // Content Patcher replaces the map after an in-game layout toggle, without a warp.
            if (!Context.IsWorldReady || !Context.IsMainPlayer) return;
            foreach (var location in new[] { Game1.getFarm(), Game1.currentLocation })
            {
                if (Supported(location) && (!LastSeededMaps.TryGetValue(location.Name, out var previous) || !ReferenceEquals(location.Map, previous)))
                    SeedFences(location);
            }
        };
        helper.Events.Player.Warped += (_, e) =>
        {
            if (Supported(e.NewLocation))
                SeedFences(e.NewLocation);
        };
    }

    private static void SeedFences(GameLocation farm)
    {
        if (!Context.IsWorldReady || !Context.IsMainPlayer)
            return;
        LastSeededMaps[farm.Name] = farm.Map;
        if (!farm.Map.Properties.TryGetValue(FrontierFenceMap.PositionsProperty, out var positions))
            return;

        foreach (string position in positions.ToString().Split(';', System.StringSplitOptions.RemoveEmptyEntries))
        {
            string key = SeededPrefix + position;
            if (farm.modData.ContainsKey(key))
                continue;
            string[] parts = position.Split(',');
            if (parts.Length != 2 || !int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y))
                continue;
            var tile = new Vector2(x, y);

            // Existing saves may have player objects/buildings/crops on these tiles. Never overwrite them,
            // and remember the skipped position so clearing it later doesn't unexpectedly spawn a fence.
            if (!farm.objects.ContainsKey(tile) && !farm.terrainFeatures.ContainsKey(tile)
                && farm.getBuildingAt(tile) == null)
                farm.objects.Add(tile, new Fence(tile, "322", false));

            // Persist independently of the object: chopping, decay and replacement must never respawn it.
            farm.modData[key] = "seeded";
        }
    }
}
