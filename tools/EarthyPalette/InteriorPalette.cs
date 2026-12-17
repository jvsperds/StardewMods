using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using EarthyExtension;

/// <summary>
/// Learns Earthy Interiors' colour shift as an OKLCh tone, from the vanilla interior tilesheets
/// and DaisyNiko's Earthy Interiors versions. Writes InteriorTone into palette.json and leaves
/// everything else in that file untouched.
/// </summary>
internal static class InteriorPalette
{
    private static readonly string[] Sheets = { "farmhouse_tiles", "townInterior", "walls_and_floors", "bathhouse_tiles" };

    public static void Run(string mods, string palettePath)
    {
        string game = Directory.GetParent(mods)!.FullName;
        string earthyDir = Path.Combine(mods, "[CP] DaisyNiko's Earthy Interiors", "assets");
        var counts = new Dictionary<uint, Dictionary<uint, int>>();
        foreach (string sheet in Sheets)
        {
            string earthyPath = Path.Combine(earthyDir, sheet + ".png");
            string vanillaPath = Path.Combine(game, "Content", "Maps", sheet + ".xnb");
            if (!File.Exists(earthyPath) || !File.Exists(vanillaPath))
                throw new FileNotFoundException("Missing interior sheet pair for " + sheet);
            var vanilla = Xnb(game, vanillaPath);
            var earthy = Png(earthyPath);
            int pairs = 0;
            for (int y = 0; y < Math.Min(vanilla.H, earthy.H); y++)
            {
                for (int x = 0; x < Math.Min(vanilla.W, earthy.W); x++)
                {
                    uint from = vanilla.Pixels[y * vanilla.W + x], to = earthy.Pixels[y * earthy.W + x];
                    // Earthy Interiors' farmhouse sheet is an overlay; transparent pixels there mean "unchanged".
                    if (from >> 24 != 255 || to >> 24 != 255) continue;
                    from &= 0xffffff; to &= 0xffffff;
                    if (!counts.TryGetValue(from, out var votes)) counts[from] = votes = new();
                    votes[to] = votes.GetValueOrDefault(to) + 1;
                    pairs++;
                }
            }
            Console.WriteLine($"{sheet}: {pairs:N0} opaque pixel pairs");
        }

        var palette = new Dictionary<uint, uint>();
        foreach (var (from, votes) in counts)
        {
            var best = votes.MaxBy(v => v.Value);
            if (best.Key != from && best.Value >= 8 && best.Value >= votes.Values.Sum() * 0.7)
                palette[from] = best.Key;
        }
        var outputs = palette.Values.ToHashSet();
        foreach (uint key in palette.Keys.Where(outputs.Contains).ToArray()) palette.Remove(key);

        var tone = Fit(palette);
        Console.WriteLine($"Learned {palette.Count} interior colour replacements.");
        Console.WriteLine("Chroma ratio by hue band: " + string.Join(", ", tone.ChromaRatio.Select(v => v.ToString("F2"))));
        Console.WriteLine("Hue shift by hue band:    " + string.Join(", ", tone.HueShift.Select(v => v.ToString("F1"))));
        Console.WriteLine("Chromatic dL: " + string.Join(", ", tone.ChromaticLightness.Select(v => v.ToString("F3")))
            + "  Neutral dL: " + string.Join(", ", tone.NeutralLightness.Select(v => v.ToString("F3")))
            + $"  Neutral cast: C {tone.NeutralChroma:F3} at {tone.NeutralHue:F0} degrees");

        // QC: how close the tone gets to Earthy Interiors on colours it has no exact replacement for, against the building tone.
        var empty = new Dictionary<uint, uint>();
        double interiorError = 0, buildingError = 0; long weight = 0;
        foreach (var (from, votes) in counts)
        {
            if (palette.ContainsKey(from)) continue;
            var best = votes.MaxBy(v => v.Value);
            if (best.Key == from) continue;
            interiorError += Distance(Palette.RecolourEarthy(from | 0xff000000, empty, tone), best.Key) * best.Value;
            buildingError += Distance(Palette.RecolourEarthy(from | 0xff000000, empty), best.Key) * best.Value;
            weight += best.Value;
        }
        if (weight > 0)
            Console.WriteLine($"Mean OKLab distance to Earthy Interiors on unmatched colours: interior tone {interiorError / weight:F4}, building tone {buildingError / weight:F4} ({weight:N0} pixels)");

        // QC on known answers: predict each learned replacement from the tone alone.
        double knownInterior = palette.Average(p => Distance(Palette.RecolourEarthy(p.Key | 0xff000000, empty, tone), p.Value));
        double knownBuilding = palette.Average(p => Distance(Palette.RecolourEarthy(p.Key | 0xff000000, empty), p.Value));
        double unchanged = palette.Average(p => Distance(p.Key, p.Value));
        Console.WriteLine($"Mean OKLab distance on the {palette.Count} learned pairs, tone only: interior tone {knownInterior:F4}, building tone {knownBuilding:F4}, no recolour {unchanged:F4}");
        // Invariants: alpha and transparency preserved.
        foreach (uint colour in counts.Keys.SelectMany(c => new[] { c, c | 0x80000000, c | 0xff000000 }))
        {
            uint result = Palette.RecolourEarthy(colour, palette, tone);
            if ((result & 0xff000000) != (colour & 0xff000000)) throw new Exception("Alpha changed");
            if (colour >> 24 == 0 && result != colour) throw new Exception("Transparent pixel changed");
        }

        var json = JsonNode.Parse(File.ReadAllText(palettePath))!.AsObject();
        // Only the tone is stored. Exact interior replacements come from Earthy Interiors' hand-painted sheets, where a
        // colour can be repainted for one specific object (a purple pixel to orange, a brown to near-black); applied to
        // unrelated third-party art they produce wrong colours, so they are used here only to measure the tone.
        json.Remove("InteriorColours");
        json["InteriorTone"] = JsonSerializer.SerializeToNode(tone);
        File.WriteAllText(palettePath, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS: alpha and transparency preserved. Wrote InteriorTone to " + palettePath);
    }

    private static Palette.Tone Fit(Dictionary<uint, uint> palette)
    {
        var rows = palette.Select(p => (S: Lch(p.Key), T: Lch(p.Value))).ToArray();
        double Median(IEnumerable<double> values, double fallback)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            return sorted.Length < 4 ? fallback : sorted[sorted.Length / 2];
        }
        double Wrap(double d) => d > 180 ? d - 360 : d < -180 ? d + 360 : d;
        var fallback = Palette.Buildings;
        var tone = new Palette.Tone { ChromaRatio = new double[12], HueShift = new double[12], ChromaticLightness = new double[4], NeutralLightness = new double[4] };
        for (int band = 0; band < 12; band++)
        {
            var sel = rows.Where(r => r.S.C > 0.04 && r.S.H >= band * 30 && r.S.H < band * 30 + 30).ToArray();
            tone.ChromaRatio[band] = Math.Round(Median(sel.Select(r => r.T.C / r.S.C), fallback.ChromaRatio[band]), 2);
            tone.HueShift[band] = Math.Round(Median(sel.Select(r => Wrap(r.T.H - r.S.H)), fallback.HueShift[band]), 1);
        }
        var bins = new[] { (0.0, 0.35), (0.35, 0.6), (0.6, 0.8), (0.8, 1.01) };
        for (int i = 0; i < 4; i++)
        {
            var (lo, hi) = bins[i];
            tone.ChromaticLightness[i] = Math.Round(Median(rows.Where(r => r.S.C > 0.04 && r.S.L >= lo && r.S.L < hi).Select(r => r.T.L - r.S.L), fallback.ChromaticLightness[i]), 3);
            tone.NeutralLightness[i] = Math.Round(Median(rows.Where(r => r.S.C <= 0.04 && r.S.L >= lo && r.S.L < hi).Select(r => r.T.L - r.S.L), fallback.NeutralLightness[i]), 3);
        }
        var neutrals = rows.Where(r => r.S.C <= 0.02 && r.T.C > 0.004).ToArray();
        tone.NeutralChroma = Math.Round(Median(neutrals.Select(r => r.T.C), fallback.NeutralChroma), 3);
        tone.NeutralHue = Math.Round(Median(neutrals.Select(r => r.T.H), fallback.NeutralHue));
        return tone;
    }

    private static (double L, double C, double H) Lch(uint rgb)
    {
        var (l, a, b) = Palette.ToOklab(rgb);
        double h = Math.Atan2(b, a) * 180 / Math.PI;
        return (l, Math.Sqrt(a * a + b * b), h < 0 ? h + 360 : h);
    }

    private static double Distance(uint x, uint y)
    {
        var p = Palette.ToOklab(x & 0xffffff); var q = Palette.ToOklab(y & 0xffffff);
        return Math.Sqrt((p.L - q.L) * (p.L - q.L) + (p.A - q.A) * (p.A - q.A) + (p.B - q.B) * (p.B - q.B));
    }

    private static (int W, int H, uint[] Pixels) Png(string path)
    {
        using var bmp = new Bitmap(path);
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var bytes = new byte[bmp.Width * bmp.Height * 4];
        Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        bmp.UnlockBits(data);
        var pixels = new uint[bmp.Width * bmp.Height];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = (uint)(bytes[i * 4 + 2] | bytes[i * 4 + 1] << 8 | bytes[i * 4] << 16 | bytes[i * 4 + 3] << 24);
        return (bmp.Width, bmp.Height, pixels);
    }

    private static (int W, int H, uint[] Pixels) Xnb(string game, string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        using var stream = new MemoryStream(bytes);
        stream.Position = (bytes[5] & 0xc0) != 0 ? 14 : 10;
        Stream decoded = stream;
        if ((bytes[5] & 0x80) != 0)
        {
            var type = Assembly.LoadFrom(Path.Combine(game, "MonoGame.Framework.dll")).GetType("MonoGame.Framework.Utilities.LzxDecoderStream")!;
            decoded = (Stream)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new object[] { stream, BitConverter.ToInt32(bytes, 10), bytes.Length - 14 }, null)!;
        }
        else if ((bytes[5] & 0x40) != 0)
            throw new Exception("LZ4 texture not supported: " + path);
        using var reader = new BinaryReader(decoded);
        int readers = reader.Read7BitEncodedInt();
        for (int i = 0; i < readers; i++) { reader.ReadString(); reader.ReadInt32(); }
        reader.Read7BitEncodedInt(); reader.Read7BitEncodedInt();
        if (reader.ReadInt32() != 0) throw new Exception("Expected uncompressed colour texture");
        int w = reader.ReadInt32(), h = reader.ReadInt32();
        reader.ReadInt32(); int size = reader.ReadInt32();
        if (size != w * h * 4) throw new Exception("Unexpected texture data size");
        return (w, h, Enumerable.Range(0, w * h).Select(_ => reader.ReadUInt32()).ToArray());
    }
}
