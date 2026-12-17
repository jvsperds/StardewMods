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
    /// Earthy's average colour shift in OKLCh: per hue band (bands centred on 15, 45, ... 345 degrees) a chroma
    /// ratio and hue shift, a lightness change by source lightness (0.2, 0.5, 0.7, 0.9) for coloured and neutral
    /// pixels, and the faint cast Earthy gives neutrals.
    /// </summary>
    internal sealed class Tone
    {
        public double[] ChromaRatio { get; set; }
        public double[] HueShift { get; set; }
        public double[] ChromaticLightness { get; set; }
        public double[] NeutralLightness { get; set; }
        public double NeutralChroma { get; set; } = 0.012;
        public double NeutralHue { get; set; } = 95;

        internal bool IsValid() => ChromaRatio?.Length == 12 && HueShift?.Length == 12
            && ChromaticLightness?.Length == 4 && NeutralLightness?.Length == 4;
    }

    /// <summary>Measured with tools/EarthyPalette from the learned vanilla/SVE -> Earthy building and map pairs.</summary>
    internal static readonly Tone Buildings = new()
    {
        ChromaRatio = new[] { 0.59, 0.59, 0.49, 0.55, 0.57, 0.69, 0.58, 0.56, 0.53, 0.61, 0.53, 0.62 },
        HueShift = new[] { 2.1, -1.5, -5.4, -10.4, -1.2, -4.5, 10.4, 8.5, 3.3, 2.4, 1.6, 8.7 },
        ChromaticLightness = new[] { -0.027, -0.061, -0.085, -0.109 },
        NeutralLightness = new[] { -0.004, -0.032, -0.071, -0.065 },
    };

    internal static readonly double[] LightnessStops = { 0.2, 0.5, 0.7, 0.9 };

    /// <summary>
    /// Full Earthy tone for art with no learned palette of its own: exact Earthy replacements first, otherwise
    /// the tone's per-hue desaturation, darkening and hue drift in OKLCh. Neutrals darken slightly and pick up the
    /// tone's faint cast. Defaults to the building tone. Alpha is never changed.
    /// </summary>
    internal static uint RecolourEarthy(uint colour, IReadOnlyDictionary<uint, uint> replacements, Tone tone = null)
    {
        tone ??= Buildings;
        uint alpha = colour & 0xff000000;
        if (alpha != 0xff000000)
            return colour;
        uint rgb = colour & 0xffffff;
        if (replacements.TryGetValue(rgb, out uint replacement))
            return alpha | replacement;

        var (l, a, b) = ToOklab(rgb);
        double c = Math.Sqrt(a * a + b * b);
        double hue = Math.Atan2(b, a) * 180 / Math.PI;
        if (hue < 0)
            hue += 360;

        // Coloured result.
        double newC = c * Band(tone.ChromaRatio, hue);
        double newH = (hue + Band(tone.HueShift, hue)) * Math.PI / 180;
        double cl = l + Stops(tone.ChromaticLightness, l);
        double ca = newC * Math.Cos(newH), cb = newC * Math.Sin(newH);

        // Neutral result: keep a little of the original cast, add the tone's neutral cast.
        double tint = tone.NeutralHue * Math.PI / 180;
        double nl = l + Stops(tone.NeutralLightness, l);
        double na = a * 0.5 + tone.NeutralChroma * Math.Cos(tint), nb = b * 0.5 + tone.NeutralChroma * Math.Sin(tint);

        // Low-chroma hues are unstable; blend from neutral to coloured between chroma 0.02 and 0.06.
        double w = Math.Clamp((c - 0.02) / 0.04, 0, 1);
        double outL = Math.Clamp(nl + (cl - nl) * w, 0, 1);
        return alpha | FromOklab(outL, na + (ca - na) * w, nb + (cb - nb) * w);
    }

    private static double Band(double[] table, double hue)
    {
        double pos = (hue - 15) / 30;
        int i = (int)Math.Floor(pos);
        double t = pos - i;
        return table[((i % 12) + 12) % 12] * (1 - t) + table[(((i + 1) % 12) + 12) % 12] * t;
    }

    private static double Stops(double[] table, double l)
    {
        if (l <= LightnessStops[0])
            return table[0] * Math.Max(0, l / LightnessStops[0]);
        for (int i = 1; i < LightnessStops.Length; i++)
        {
            if (l <= LightnessStops[i])
            {
                double t = (l - LightnessStops[i - 1]) / (LightnessStops[i] - LightnessStops[i - 1]);
                return table[i - 1] * (1 - t) + table[i] * t;
            }
        }
        return table[^1];
    }

    private static double ToLinear(double x) => x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    private static double ToGamma(double x) => x <= 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;

    // Packed colours keep red in the low byte, as MonoGame's Color.PackedValue does.
    internal static (double L, double A, double B) ToOklab(uint rgb)
    {
        double r = ToLinear((rgb & 255) / 255.0), g = ToLinear(((rgb >> 8) & 255) / 255.0), b = ToLinear(((rgb >> 16) & 255) / 255.0);
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    internal static uint FromOklab(double L, double A, double B)
    {
        double l = Math.Pow(L + 0.3963377774 * A + 0.2158037573 * B, 3);
        double m = Math.Pow(L - 0.1055613458 * A - 0.0638541728 * B, 3);
        double s = Math.Pow(L - 0.0894841775 * A - 1.2914855480 * B, 3);
        uint Channel(double v) => (uint)Math.Round(Math.Clamp(ToGamma(Math.Clamp(v, 0, 1)), 0, 1) * 255);
        return Channel(4.0767416621 * l - 3.3077058083 * m + 0.2309699292 * s)
            | Channel(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s) << 8
            | Channel(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s) << 16;
    }
}
