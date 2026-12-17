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

    /// <summary>
    /// Building recolour that also moves saturated foliage greens (vines, planters, ivy) toward the
    /// greens Earthy uses for nearby source colours, instead of only softening them.
    /// Non-foliage colours get exactly the same result as <see cref="Recolour"/> with softening.
    /// </summary>
    internal static uint RecolourFoliage(uint colour, IReadOnlyDictionary<uint, uint> replacements, (uint From, uint To)[] sources)
    {
        uint result = Recolour(colour, replacements, true);
        uint alpha = colour & 0xff000000;
        uint rgb = colour & 0xffffff;
        if (alpha != 0xff000000 || replacements.ContainsKey(rgb))
            return result;
        double r = rgb & 255, g = (rgb >> 8) & 255, b = (rgb >> 16) & 255;
        double high = Math.Max(r, Math.Max(g, b)), low = Math.Min(r, Math.Min(g, b));
        if (high < 35 || high - low < 30)
            return result;
        double hue = high == r ? 60 * (((g - b) / (high - low)) % 6) : high == g ? 60 * ((b - r) / (high - low) + 2) : 60 * ((r - g) / (high - low) + 4);
        if (hue < 0)
            hue += 360;
        if (hue < 65 || hue > 150)
            return result;

        // Inverse-distance blend of the Earthy shifts learned for the closest source colours.
        const double Radius = 40;
        const int Neighbours = 6;
        Span<double> bestDistance = stackalloc double[Neighbours];
        Span<int> bestIndex = stackalloc int[Neighbours];
        bestDistance.Fill(double.MaxValue);
        bestIndex.Fill(-1);
        for (int i = 0; i < sources.Length; i++)
        {
            uint s = sources[i].From;
            double dr = (s & 255) - r, dg = ((s >> 8) & 255) - g, db = ((s >> 16) & 255) - b;
            double d = Math.Sqrt(2 * dr * dr + 4 * dg * dg + 3 * db * db);
            if (d >= Radius || d >= bestDistance[Neighbours - 1])
                continue;
            int slot = Neighbours - 1;
            while (slot > 0 && bestDistance[slot - 1] > d)
            {
                bestDistance[slot] = bestDistance[slot - 1];
                bestIndex[slot] = bestIndex[slot - 1];
                slot--;
            }
            bestDistance[slot] = d;
            bestIndex[slot] = i;
        }
        if (bestIndex[0] < 0)
            return result;
        double weight = 0, shiftR = 0, shiftG = 0, shiftB = 0;
        for (int n = 0; n < Neighbours && bestIndex[n] >= 0; n++)
        {
            var (from, to) = sources[bestIndex[n]];
            double w = 1 / (bestDistance[n] + 4);
            weight += w;
            shiftR += w * ((double)(to & 255) - (from & 255));
            shiftG += w * ((double)((to >> 8) & 255) - ((from >> 8) & 255));
            shiftB += w * ((double)((to >> 16) & 255) - ((from >> 16) & 255));
        }
        double confidence = 1 - bestDistance[0] / Radius;
        double fr = result & 255, fg = (result >> 8) & 255, fb = (result >> 16) & 255;
        uint outR = (uint)Math.Round(Math.Clamp(confidence * (r + shiftR / weight) + (1 - confidence) * fr, 0, 255));
        uint outG = (uint)Math.Round(Math.Clamp(confidence * (g + shiftG / weight) + (1 - confidence) * fg, 0, 255));
        uint outB = (uint)Math.Round(Math.Clamp(confidence * (b + shiftB / weight) + (1 - confidence) * fb, 0, 255));
        return alpha | outR | (outG << 8) | (outB << 16);
    }
}
