using System.Collections.Generic;
using System.Linq;
using xTile;
using xTile.Tiles;

namespace StardewValleyExpanded;

/// <summary>Converts only Frontier's wooden fence artwork, not bridges, walls or quest barriers.</summary>
internal static class FrontierFenceMap
{
    internal const string EnabledProperty = "SVE.InteractiveFrontierFences";
    internal const string PositionsProperty = "SVE.InteractiveFrontierFencePositions";

    internal static bool IsFence(Tile tile)
    {
        if (tile == null)
            return false;

        // Match tilesheet IDs, not texture filenames, so seasonal/recolour textures still work.
        string sheet = tile.TileSheet.Id.ToLowerInvariant();
        if (sheet == "untitled tile sheet"
            && System.IO.Path.GetFileNameWithoutExtension(tile.TileSheet.ImageSource.Replace('\\', '/')).EndsWith("_outdoorsTileSheet", System.StringComparison.OrdinalIgnoreCase))
            sheet = "spring_outdoorstilesheet";
        int index = tile.TileIndex;
        if (sheet == "spring_outdoorstilesheet")
            return index is 358 or 359 or 360 or 361 or 383 or 384 or 385 or 386 or 409 or 411 or 434 or 436;
        if (sheet == "zspring_town")
            return index is 739 or 740 or 771 or 772 or 800 or 801 or 802 or 803 or 804
                or 832 or 833 or 834 or 835 or 836 or 864 or 866 or 867 or 868
                or 896 or 897 or 898 or 899 or 900 or 928 or 929 or 930;
        return false;
    }

    internal static void Convert(Map map)
    {
        if (!map.Properties.TryGetValue(EnabledProperty, out var enabled) || enabled.ToString() != "true")
            return;

        var buildings = map.GetLayer("Buildings");
        if (buildings == null)
            return;

        // Only collision-layer tiles are fence footprints. Upper artwork must not create a second row.
        var positions = new HashSet<string>();
        if (map.Properties.TryGetValue(PositionsProperty, out var previous))
            positions.UnionWith(previous.ToString().Split(';', System.StringSplitOptions.RemoveEmptyEntries));

        for (int y = 0; y < buildings.LayerHeight; y++)
        {
            for (int x = 0; x < buildings.LayerWidth; x++)
            {
                if (IsFence(buildings.Tiles[x, y]))
                    positions.Add($"{x},{y}");
            }
        }

        foreach (var layer in map.Layers)
        {
            // Never edit ground, path spawn markers or water. Only remove known fence artwork.
            if (!layer.Id.StartsWith("Buildings") && !layer.Id.StartsWith("Front") && !layer.Id.StartsWith("AlwaysFront"))
                continue;
            for (int y = 0; y < layer.LayerHeight; y++)
            {
                for (int x = 0; x < layer.LayerWidth; x++)
                {
                    if (IsFence(layer.Tiles[x, y]))
                        layer.Tiles[x, y] = null;
                }
            }
        }

        map.Properties[PositionsProperty] = string.Join(";", positions.OrderBy(p => p));
    }
}
