using System;
using System.Collections.Generic;

namespace EarthyExtension;

internal static class Palette
{
    internal static uint Recolour(uint colour, IReadOnlyDictionary<uint, uint> replacements, bool softenUnmatched)
    {
        uint alpha = colour & 0xff000000;
        // GPU textures use premultiplied alpha. Keep translucent shading pixels byte-for-byte intact.
        if (alpha != 0xff000000)
            return colour;
        uint rgb = colour & 0xffffff;
        if (replacements.TryGetValue(rgb, out uint replacement))
            return alpha | replacement;
        if (!softenUnmatched)
            return colour;

        // Restrained fallback for building/tractor colours absent from the learned palette.
        // Preserve luminance contrast, transparency, dark outlines, white snow and neutral metal.
        double r = colour & 255;
        double g = (colour >> 8) & 255;
        double b = (colour >> 16) & 255;
        double high = Math.Max(r, Math.Max(g, b));
        double low = Math.Min(r, Math.Min(g, b));
        if (high < 35 || high - low < 18 || low > 210)
            return colour;
        double luminance = r * 0.299 + g * 0.587 + b * 0.114;
        r = (r * 0.78 + luminance * 0.22) * 0.97;
        g = (g * 0.78 + luminance * 0.22) * 0.95;
        b = (b * 0.78 + luminance * 0.22) * 0.92;
        return alpha | (uint)r | ((uint)g << 8) | ((uint)b << 16);
    }
}
