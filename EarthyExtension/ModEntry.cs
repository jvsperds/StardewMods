using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace EarthyExtension;

public sealed class ModEntry : Mod
{
    private Config Settings;
    private PaletteData Data;
    private Dictionary<uint, uint> Colours;

    private const string FarmerBeansId = "FarmerBeans.PremBuildingsCP";
    private static readonly HashSet<string> FarmerBeansBuildings = new(StringComparer.OrdinalIgnoreCase)
    {
        "Buildings/SVE_PremiumCoop", "Buildings/SVE_PremiumBarn", "Buildings/SVE_Winery"
    };
    // Grandpa's Shed area that FarmerBeans redraws on each seasonal z_extras sheet.
    private static readonly Rectangle FarmerBeansShed = new(0, 1344, 160, 352);
    // Tilesheet of the local Farmhouse Basement 1.6 port: 2016 bathroom tiles that have no 1.6 farmhouse_tiles
    // equivalent, so Earthy Interiors never recolours them.
    private const string BasementPortId = "Jasper.FarmhouseBasementPort";
    private const string BasementPortTiles = "Maps/Jasper_FarmhouseBasementPort_tiles";
    private static readonly Dictionary<uint, uint> NoReplacements = new();
    private Palette.Tone InteriorTone;
    // Horse Overhaul draws its own stable.png straight from its mod folder, so AssetRequested never sees it.
    private const string HorseOverhaulId = "Goldenrevolver.HorseOverhaul";
    private static ModEntry Instance;
    private static MethodInfo UsesOwnStable;
    private static readonly ConditionalWeakTable<Texture2D, object> RecolouredStables = new();
    private readonly Dictionary<string, string> Report = new(StringComparer.OrdinalIgnoreCase);

    public override void Entry(IModHelper helper)
    {
        Settings = helper.ReadConfig<Config>();
        Data = helper.Data.ReadJsonFile<PaletteData>("palette.json");
        if (Data == null)
        {
            Monitor.Log("Missing palette.json; no textures will be changed.", LogLevel.Error);
            return;
        }
        Colours = Data.Colours.ToDictionary(p => uint.Parse(p.Key, NumberStyles.HexNumber), p => uint.Parse(p.Value, NumberStyles.HexNumber));
        bool farmerBeans = Settings.FarmerBeansBuildings && helper.ModRegistry.IsLoaded(FarmerBeansId);
        InteriorTone = Data.InteriorTone?.IsValid() == true ? Data.InteriorTone : null;
        if (Settings.FarmhouseBasementPort && helper.ModRegistry.IsLoaded(BasementPortId))
            Monitor.Log(InteriorTone != null
                ? "Farmhouse Basement 1.6 port detected; using the Earthy Interiors tone for its bathroom tiles."
                : "Farmhouse Basement 1.6 port detected, but palette.json has no InteriorTone; its tiles are left unchanged.", LogLevel.Debug);
        if (farmerBeans)
            Monitor.Log("FarmerBeans' Premium Farm Buildings detected; using full Earthy tone recolour for its buildings and Grandpa's Shed.", LogLevel.Debug);
        if (Settings.Enabled && Settings.FarmBuildings && helper.ModRegistry.IsLoaded(HorseOverhaulId))
            helper.Events.GameLoop.GameLaunched += (_, _) => PatchHorseOverhaul();
        helper.ConsoleCommands.Add("earthy_report", "List recoloured textures and changed pixel counts for this session.", (_, _) =>
        {
            foreach (var entry in Report.OrderBy(p => p.Key))
                Monitor.Log($"{entry.Key}: {entry.Value}", LogLevel.Info);
        });
        helper.Events.Content.AssetRequested += (_, e) =>
        {
            if (!Settings.Enabled || e.DataType != typeof(Texture2D))
                return;
            string name = e.NameWithoutLocale.Name.Replace('\\', '/');
            bool tractor = name.Equals("Mods/Pathoschild.TractorMod/Tractor", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Mods/Pathoschild.TractorMod/Garage", StringComparison.OrdinalIgnoreCase);
            bool garage = name.Equals("Mods/Pathoschild.TractorMod/Garage", StringComparison.OrdinalIgnoreCase);
            bool building = name.StartsWith("Buildings/", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("PaintMask", StringComparison.OrdinalIgnoreCase)
                && !name.EndsWith("/Error", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("Pet Bowl", StringComparison.OrdinalIgnoreCase)
                && !name.EndsWith("/Shipping Bin", StringComparison.OrdinalIgnoreCase)
                && !name.EndsWith("/TractorGarage", StringComparison.OrdinalIgnoreCase);
            bool map = Settings.FrontierTiles && Data.Tiles.ContainsKey(name);
            bool bridge = Settings.PlankBridges && name.Equals("LooseSprites/SuspensionBridge", StringComparison.OrdinalIgnoreCase);
            bool minecart = Settings.Minecarts && name.StartsWith("Maps/", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith("_outdoorsTileSheet", StringComparison.OrdinalIgnoreCase);
            // Full Earthy tone for every farm building; FarmerBeans' buildings always get it while that integration is on.
            // The tractor garage is a building too, but follows the Tractor switch.
            bool fullTone = building && Settings.FarmBuildings
                && (Settings.FullEarthyTone || farmerBeans && FarmerBeansBuildings.Contains(name))
                || garage && Settings.Tractor && Settings.FullEarthyTone;
            bool fbShed = farmerBeans && name.StartsWith("Maps/", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith("_z_extras", StringComparison.OrdinalIgnoreCase);
            bool interior = Settings.FarmhouseBasementPort && InteriorTone != null
                && name.Equals(BasementPortTiles, StringComparison.OrdinalIgnoreCase);
            if (!(tractor && Settings.Tractor) && !(building && Settings.FarmBuildings) && !map && !bridge && !minecart && !fbShed && !interior)
                return;

            // Execute after CP's existing Earthy patches. Exclude their rectangles on shared atlases.
            e.Edit(asset =>
            {
                var image = asset.AsImage();
                var pixels = new Color[image.Data.Width * image.Data.Height];
                image.Data.GetData(pixels);
                bool[] allowed = null;
                if (map || fbShed)
                    allowed = new bool[pixels.Length];
                if (map)
                {
                    foreach (string cell in Data.Tiles[name])
                    {
                        string[] xy = cell.Split(',');
                        var rect = new Rectangle(int.Parse(xy[0]) * 16, int.Parse(xy[1]) * 16, 16, 16);
                        for (int py = rect.Top; py < Math.Min(rect.Bottom, image.Data.Height); py++)
                        {
                            for (int px = rect.Left; px < Math.Min(rect.Right, image.Data.Width); px++)
                                allowed[py * image.Data.Width + px] = true;
                        }
                    }
                    if (Data.Protected.TryGetValue(name, out var protectedAreas))
                    {
                        foreach (var r in protectedAreas)
                        {
                            for (int py = r.Y; py < Math.Min(r.Y + r.Height, image.Data.Height); py++)
                            {
                                for (int px = r.X; px < Math.Min(r.X + r.Width, image.Data.Width); px++)
                                    allowed[py * image.Data.Width + px] = false;
                            }
                        }
                    }
                }
                var cache = new Dictionary<uint, uint>();
                var toneCache = new Dictionary<uint, uint>();
                int changed = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    int x = i % image.Data.Width, y = i / image.Data.Width;
                    // Two stacked vanilla cart sprite cells; exclude the bus, track, lamps and UI.
                    bool cartPixel = minecart && x >= 128 && x < 144 && y >= 592 && y < 624;
                    // FarmerBeans' shed artwork is a building, so it gets the building treatment instead of exact-only map colours.
                    bool shedPixel = fbShed && FarmerBeansShed.Contains(x, y);
                    if (allowed != null && !allowed[i] && !cartPixel && !shedPixel || !map && minecart && !cartPixel)
                        continue;
                    uint original = pixels[i].PackedValue;
                    uint recoloured;
                    if (interior)
                    {
                        // Tone only: exact Earthy Interiors replacements are object-specific repaints and misfire on unrelated art.
                        if (!toneCache.TryGetValue(original, out recoloured))
                            toneCache[original] = recoloured = Palette.RecolourEarthy(original, NoReplacements, InteriorTone);
                    }
                    else if (fullTone || shedPixel)
                    {
                        if (!toneCache.TryGetValue(original, out recoloured))
                            toneCache[original] = recoloured = Palette.RecolourEarthy(original, Colours);
                    }
                    else if (cartPixel)
                        recoloured = Palette.Recolour(original, Colours, true);
                    else if (!cache.TryGetValue(original, out recoloured))
                    {
                        recoloured = Palette.Recolour(original, Colours, building || tractor);
                        cache[original] = recoloured;
                    }
                    if (original != recoloured)
                    {
                        pixels[i] = new Color { PackedValue = recoloured };
                        changed++;
                    }
                }
                image.Data.SetData(pixels);
                Report[name] = $"{changed:N0} pixels recoloured; dimensions {image.Data.Width}x{image.Data.Height} preserved";
            }, (AssetEditPriority)10000);
        };
    }

    private void PatchHorseOverhaul()
    {
        try
        {
            Type type = AccessTools.TypeByName("HorseOverhaul.HorseOverhaul");
            MethodInfo empty = type == null ? null : AccessTools.PropertyGetter(type, "EmptyTroughTexture");
            MethodInfo filled = type == null ? null : AccessTools.PropertyGetter(type, "FilledTroughTexture");
            UsesOwnStable = type == null ? null : AccessTools.PropertyGetter(type, "UsingMyStableTextures");
            if (empty == null || filled == null || UsesOwnStable == null)
            {
                Monitor.Log("Horse Overhaul's stable textures weren't found (its code may have changed); its stable keeps its original colours.", LogLevel.Warn);
                return;
            }
            Instance = this;
            var harmony = new Harmony(ModManifest.UniqueID);
            var postfix = new HarmonyMethod(typeof(ModEntry), nameof(AfterStableTexture));
            harmony.Patch(empty, postfix: postfix);
            harmony.Patch(filled, postfix: postfix);
            Monitor.Log("Horse Overhaul detected; recolouring its stable and water trough.", LogLevel.Debug);
        }
        catch (Exception ex)
        {
            Monitor.Log($"Couldn't patch Horse Overhaul; its stable keeps its original colours.\n{ex}", LogLevel.Warn);
        }
    }

    /// <summary>Recolour each stable texture Horse Overhaul builds, once, after its trough overlays are merged.</summary>
    private static void AfterStableTexture(object __instance, Texture2D __result)
    {
        // Otherwise it copies Buildings/Stable, which the asset edit has already recoloured.
        if (__result == null || RecolouredStables.TryGetValue(__result, out _) || !(bool)UsesOwnStable.Invoke(__instance, null))
            return;
        RecolouredStables.Add(__result, null);
        var pixels = new Color[__result.Width * __result.Height];
        __result.GetData(pixels);
        int changed = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            uint original = pixels[i].PackedValue;
            uint recoloured = Instance.Settings.FullEarthyTone
                ? Palette.RecolourEarthy(original, Instance.Colours)
                : Palette.Recolour(original, Instance.Colours, true);
            if (original == recoloured)
                continue;
            pixels[i] = new Color { PackedValue = recoloured };
            changed++;
        }
        __result.SetData(pixels);
        Instance.Report[__result.Name ?? "Horse Overhaul stable"] = $"{changed:N0} pixels recoloured; dimensions {__result.Width}x{__result.Height} preserved";
    }
}

public sealed class Config
{
    public bool Enabled { get; set; } = true;
    public bool FarmBuildings { get; set; } = true;
    public bool Tractor { get; set; } = true;
    public bool FrontierTiles { get; set; } = true;
    public bool PlankBridges { get; set; } = true;
    public bool Minecarts { get; set; } = true;
    public bool FarmerBeansBuildings { get; set; } = true;
    public bool FullEarthyTone { get; set; } = true;
    public bool FarmhouseBasementPort { get; set; } = true;
}

internal sealed class PaletteData
{
    public Dictionary<string, string> Colours { get; set; } = new();
    // Earthy Interiors' measured colour shift (tools/EarthyPalette --interiors).
    public Palette.Tone InteriorTone { get; set; }
    public Dictionary<string, HashSet<string>> Tiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<Area>> Protected { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

internal sealed class Area
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}
