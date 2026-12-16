using System;
using System.Collections.Generic;

namespace PickBlock;

internal static class Transfer
{
    internal static int Find<T>(IList<T> items, Func<T, bool> matches) where T : class
    {
        for (int i = 0; i < items.Count; i++)
            if (items[i] != null && matches(items[i])) return i;
        return -1;
    }

    internal static bool FromBackpack<T>(IList<T> backpack, int selected, Func<T, bool> matches) where T : class
    {
        if (selected < 0 || selected >= backpack.Count) return false;
        int source = Find(backpack, matches);
        if (source < 0) return false;
        (backpack[selected], backpack[source]) = (backpack[source], backpack[selected]);
        return true;
    }

    internal static bool FromChest<T>(IList<T> backpack, int selected, IList<T> chest, Func<T, bool> matches) where T : class
    {
        if (selected < 0 || selected >= backpack.Count || ReferenceEquals(backpack, chest)) return false;
        int source = Find(chest, matches);
        if (source < 0) return false;
        int empty = backpack[selected] == null ? selected : FindEmpty(backpack);
        if (empty < 0) return false;
        T retrieved = chest[source];
        T displaced = backpack[selected];
        chest[source] = null;
        backpack[empty] = displaced;
        backpack[selected] = retrieved;
        return true;
    }

    private static int FindEmpty<T>(IList<T> items) where T : class
    {
        for (int i = 0; i < items.Count; i++) if (items[i] == null) return i;
        return -1;
    }
}
