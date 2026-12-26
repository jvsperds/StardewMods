using System;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace BetterCraftingBridge;

/// <summary>The parts of Better Game Menu's API used here.</summary>
public interface IBetterGameMenuApi
{
    IBetterGameMenu? AsMenu(IClickableMenu menu);
}

/// <summary>The parts of Better Game Menu's menu used here.</summary>
public interface IBetterGameMenu
{
    bool TryGetPage(string target, out IClickableMenu? page, bool forceCreation = false);
}

public sealed class ModEntry : Mod
{
    private const string PageTypeName = "Leclair.Stardew.BetterCrafting.Menus.BetterCraftingPage";
    private const string HoverPatchTypeName = "DaLion.Professions.Framework.Patchers.Integration.BetterCrafting.BetterCraftingPagePerformHoverActionPatcher";

    private static IBetterGameMenuApi? GameMenuApi;
    private static Type? PageType;
    private static FieldInfo? ActiveRecipe;
    private static FieldInfo? HoverRecipe;

    public override void Entry(IModHelper helper)
    {
        helper.Events.GameLoop.GameLaunched += (_, _) => Apply();
    }

    private void Apply()
    {
        // Better Crafting is optional so that disabling it doesn't make SMAPI report this mod as broken.
        if (!Helper.ModRegistry.IsLoaded("leclair.bettercrafting"))
            return;

        var harmony = new Harmony(ModManifest.UniqueID);
        PageType = AccessTools.TypeByName(PageTypeName);

        if (Helper.ModRegistry.IsLoaded("leclair.bettergamemenu"))
        {
            GameMenuApi = Helper.ModRegistry.GetApi<IBetterGameMenuApi>("leclair.bettergamemenu");
            TryPatch(harmony, "menu lookup", GameMenuApi is null || PageType is null ? null : AccessTools.Method("Leclair.Stardew.BetterCrafting.ModAPI:GetActiveMenu"),
                postfix: nameof(FindPageInBetterGameMenu));
        }

        if (Helper.ModRegistry.IsLoaded("DaLion.Professions"))
        {
            ActiveRecipe = PageType is null ? null : AccessTools.Field(PageType, "activeRecipe");
            HoverRecipe = PageType is null ? null : AccessTools.Field(PageType, "hoverRecipe");
            TryPatch(harmony, "bulk crafting", ActiveRecipe is null || HoverRecipe is null ? null : AccessTools.Method(HoverPatchTypeName + ":BetterCraftingPagePerformHoverActionPostfix"),
                prefix: nameof(SkipWhenNothingIsHovered));
        }
    }

    private void TryPatch(Harmony harmony, string name, MethodBase? target, string? prefix = null, string? postfix = null)
    {
        if (target is null)
        {
            Monitor.Log($"The {name} fix was not applied: the code it targets has changed. An update to one of the crafting mods may have made it unnecessary.", LogLevel.Warn);
            return;
        }

        try
        {
            harmony.Patch(target,
                prefix: prefix is null ? null : new HarmonyMethod(typeof(ModEntry), prefix),
                postfix: postfix is null ? null : new HarmonyMethod(typeof(ModEntry), postfix));
            Monitor.Log($"Applied the {name} fix.");
        }
        catch (Exception ex)
        {
            Monitor.Log($"The {name} fix could not be applied: {ex}", LogLevel.Error);
        }
    }

    /// <summary>Better Crafting only looks for its page in the vanilla GameMenu, so its API returns null when Better Game Menu hosts the page.</summary>
    private static void FindPageInBetterGameMenu(ref object? __result)
    {
        if (__result is not null || GameMenuApi is null)
            return;

        for (IClickableMenu? menu = Game1.activeClickableMenu; menu is not null; menu = menu.GetChildMenu())
        {
            if (GameMenuApi.AsMenu(menu) is { } gameMenu
                && gameMenu.TryGetPage("Crafting", out IClickableMenu? page)
                && PageType!.IsInstanceOfType(page))
            {
                __result = page;
                return;
            }
        }
    }

    /// <summary>While the bulk crafting window is open, a recipe is active but none is hovered. Walk of Life assumes both and throws on every update.</summary>
    /// <param name="__0">The crafting page. The patched method is static, so its own '__instance' parameter must be read by position.</param>
    private static bool SkipWhenNothingIsHovered(IClickableMenu __0)
    {
        return HoverRecipe!.GetValue(__0) is not null || ActiveRecipe!.GetValue(__0) is null;
    }
}
