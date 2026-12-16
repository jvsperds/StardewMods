using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewValley.Network;
using Object = StardewValley.Object;

namespace PickBlock;

public sealed class ModEntry : Mod
{
    private Config Settings;
    private BetterChestsAdapter BetterChests;
    private bool Pending;

    public override void Entry(IModHelper helper)
    {
        Settings = helper.ReadConfig<Config>();
        helper.Events.GameLoop.GameLaunched += OnLaunched;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Pending = false;
        helper.Events.Input.ButtonPressed += OnButton;
    }

    private void OnLaunched(object sender, GameLaunchedEventArgs e)
    {
        try { var api = Helper.ModRegistry.GetApi("furyx639.BetterChests"); if (api != null) BetterChests = new BetterChestsAdapter(api); }
        catch (Exception ex) { Monitor.Log($"Better Chests API unavailable; using ordinary chest inventories. {ex.Message}", LogLevel.Warn); }
        var menu = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (menu == null) return;
        menu.Register(ModManifest, () => Settings = new Config(), () => Helper.WriteConfig(Settings));
        menu.AddBoolOption(ModManifest, () => Settings.Enabled, v => Settings.Enabled = v, () => "Enable Pick Block");
        menu.AddTextOption(ModManifest, () => Settings.SearchMode, v => Settings.SearchMode = v,
            () => "Search mode", () => "Search your backpack first, then optionally chests in visited locations.",
            new[] { "BackpackOnly", "KnownChests" });
        menu.AddKeybind(ModManifest, () => Settings.PickButton, v => Settings.PickButton = v, () => "Pick object");
        menu.AddKeybind(ModManifest, () => Settings.ToggleModeButton, v => Settings.ToggleModeButton = v, () => "Toggle search mode");
    }

    private void OnButton(object sender, ButtonPressedEventArgs e)
    {
        if (!Settings.Enabled || !Context.IsWorldReady || Game1.activeClickableMenu != null || Game1.eventUp || Game1.player.UsingTool)
            return;
        if (e.Button == Settings.ToggleModeButton)
        {
            Settings.SearchMode = Settings.SearchMode == "KnownChests" ? "BackpackOnly" : "KnownChests";
            Helper.WriteConfig(Settings);
            Helper.Input.Suppress(e.Button);
            Message(Settings.SearchMode == "KnownChests" ? "Pick Block: backpack + known chests" : "Pick Block: backpack only");
            return;
        }
        if (e.Button != Settings.PickButton || Pending) return;
        string target = GetTarget(e.Cursor.Tile);
        if (target == null) return;
        Helper.Input.Suppress(e.Button);
        var player = Game1.player;
        int selected = player.CurrentToolIndex;
        if (selected < 0 || selected >= player.Items.Count) return;
        bool Matches(Item item) => item.QualifiedItemId == target;
        if (player.Items[selected] != null && Matches(player.Items[selected])) return;
        Item selectedBefore = player.Items[selected];
        if (Transfer.FromBackpack(player.Items, selected, Matches))
        {
            UpdateHeldItem(player, selectedBefore);
            Game1.playSound("smallSelect");
            return;
        }
        if (Settings.SearchMode != "KnownChests") { Message("No matching item in your backpack."); return; }

        var locations = new List<GameLocation>();
        Utility.ForEachLocation(location => { locations.Add(location); return true; });
        foreach (var location in locations.OrderByDescending(l => l == player.currentLocation))
        {
            if (location != player.currentLocation && !player.locationsVisited.Contains(location.Name)
                && !player.locationsVisited.Contains(location.NameOrUniqueName)) continue;
            foreach (var entry in location.objects.Pairs)
            {
                if (entry.Value is not Chest chest || chest.fridge.Value) continue;
                IList<Item> items = chest.GetItemsForPlayer(player.UniqueMultiplayerID);
                NetMutex mutex = chest.GetMutex();
                if (BetterChests != null && BetterChests.TryGetOne(location, entry.Key, out var container))
                {
                    items = container.Items;
                    mutex = container.Mutex ?? mutex;
                }
                if (mutex.IsLocked() || Transfer.Find(items, Matches) < 0) continue;
                var previous = player.Items[selected];
                var source = items;
                ulong save = Game1.uniqueIDForThisGame;
                Pending = true;
                mutex.RequestLock(() =>
                {
                    try
                    {
                        if (!Context.IsWorldReady || Game1.uniqueIDForThisGame != save || Game1.player != player
                            || !Settings.Enabled || Settings.SearchMode != "KnownChests" || Game1.activeClickableMenu != null
                            || player.CurrentToolIndex != selected || selected >= player.Items.Count
                            || !location.objects.TryGetValue(entry.Key, out var liveChest) || !ReferenceEquals(liveChest, chest)
                            || !ReferenceEquals(player.Items[selected], previous)) return;
                        if (Transfer.FromChest(player.Items, selected, source, Matches))
                        {
                            UpdateHeldItem(player, previous);
                            Game1.playSound("smallSelect");
                        }
                        else Message("Keep one backpack slot empty to retrieve an item from a chest.");
                    }
                    finally { Pending = false; mutex.ReleaseLock(); }
                }, () => { Pending = false; Message("That chest is busy. Try again."); });
                return;
            }
        }
        Message("No matching item in your backpack or available known chests.");
    }

    private static string GetTarget(Vector2 tile)
    {
        var location = Game1.currentLocation;
        if (location.objects.TryGetValue(tile, out Object obj))
            return obj is Fence fence && fence.isGate.Value ? "(O)325" : obj.QualifiedItemId;
        if (location.terrainFeatures.TryGetValue(tile, out var terrain) && terrain is Flooring floor)
        {
            string item = floor.GetData()?.ItemId;
            return string.IsNullOrEmpty(item) ? null : ItemRegistry.QualifyItemId(item);
        }
        var furniture = location.furniture.FirstOrDefault(f => f.GetBoundingBox().Contains((int)tile.X * 64 + 32, (int)tile.Y * 64 + 32));
        return furniture?.QualifiedItemId;
    }

    private static void Message(string text) => Game1.addHUDMessage(new HUDMessage(text));

    private static void UpdateHeldItem(Farmer player, Item previous)
    {
        previous?.actionWhenStopBeingHeld(player);
        player.CurrentItem?.actionWhenBeingHeld(player);
    }
}

public sealed class Config
{
    public bool Enabled { get; set; } = true;
    public string SearchMode { get; set; } = "BackpackOnly";
    public SButton PickButton { get; set; } = SButton.MouseMiddle;
    public SButton ToggleModeButton { get; set; } = SButton.F7;
}


