using System;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Network;

namespace PickBlock;

// Use the concrete API to avoid SMAPI's unsupported out-container proxy mapping.
internal sealed class BetterChestsAdapter
{
    private readonly object api;
    private readonly System.Reflection.MethodInfo lookup;
    public BetterChestsAdapter(object api)
    {
        this.api = api;
        lookup = System.Linq.Enumerable.Single(api.GetType().GetMethods(), m =>
            m.Name == "TryGetOne" && m.GetParameters().Length == 3
            && m.GetParameters()[0].ParameterType == typeof(GameLocation)
            && m.GetParameters()[1].ParameterType == typeof(Vector2));
    }
    public bool TryGetOne(GameLocation location, Vector2 tile, out Storage container)
    {
        object[] args = { location, tile, null };
        container = null;
        if (!(bool)lookup.Invoke(api, args) || args[2] == null) return false;
        var value = args[2];
        var contract = lookup.GetParameters()[2].ParameterType.GetElementType();
        container = new Storage((IInventory)contract.GetProperty("Items").GetValue(value),
            (NetMutex)contract.GetProperty("Mutex").GetValue(value));
        return true;
    }
    internal sealed record Storage(IInventory Items, NetMutex Mutex);
}
public interface IGenericModConfigMenuApi
{
    void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);
    void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name, Func<string> tooltip = null, string fieldId = null);
    void AddTextOption(IManifest mod, Func<string> getValue, Action<string> setValue, Func<string> name, Func<string> tooltip = null, string[] allowedValues = null, Func<string, string> formatAllowedValue = null, string fieldId = null);
    void AddKeybind(IManifest mod, Func<SButton> getValue, Action<SButton> setValue, Func<string> name, Func<string> tooltip = null, string fieldId = null);
}

