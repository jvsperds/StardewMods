using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

if (args.Length == 3 && args[0] == "--interiors")
{
    InteriorPalette.Run(args[1], args[2]);
    return;
}

string repo = args[0];
string mods = args[1];
string game = Directory.GetParent(mods)!.FullName;
var counts = new Dictionary<uint, Dictionary<uint, int>>();
var protectedAreas = new Dictionary<string, List<Dictionary<string, int>>>(StringComparer.OrdinalIgnoreCase);
var tiles = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
string[] seasons = ["spring", "summer", "fall", "winter"];
var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

static (int W, int H, uint[] Pixels) Png(string path)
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

(int W, int H, uint[] Pixels) Xnb(string path)
{
    byte[] bytes = File.ReadAllBytes(path);
    using var stream = new MemoryStream(bytes);
    stream.Position = (bytes[5] & 0xc0) != 0 ? 14 : 10;
    Stream decoded = stream;
    if ((bytes[5] & 0x80) != 0)
    {
        var assembly = Assembly.LoadFrom(Path.Combine(game, "MonoGame.Framework.dll"));
        var type = assembly.GetType("MonoGame.Framework.Utilities.LzxDecoderStream")!;
        decoded = (Stream)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, [stream, BitConverter.ToInt32(bytes, 10), bytes.Length - 14], null)!;
    }
    else if ((bytes[5] & 0x40) != 0)
        throw new Exception("LZ4 texture not supported by palette builder: " + path);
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

void Compare((int W, int H, uint[] Pixels) original, (int W, int H, uint[] Pixels) earthy)
{
    if (original.W != earthy.W || original.H != earthy.H) return;
    for (int i = 0; i < original.Pixels.Length; i++)
    {
        uint from = original.Pixels[i], to = earthy.Pixels[i];
        if ((from >> 24) != 255 || (to >> 24) != 255) continue;
        from &= 0xffffff; to &= 0xffffff;
        if (!counts.TryGetValue(from, out var votes)) counts[from] = votes = new();
        votes[to] = votes.GetValueOrDefault(to) + 1;
    }
}

foreach (string season in seasons)
{
    foreach (string suffix in new[] { "outdoorsTileSheet", "outdoorsTileSheet2", "town" })
    {
        string earthy = Path.Combine(mods, "[CP] DaisyNiko's Earthy Recolour", "assets", "Maps", $"{season}_{suffix}.png");
        string original = Path.Combine(game, "Content", "Maps", $"{season}_{suffix}.xnb");
        if (File.Exists(earthy) && File.Exists(original)) Compare(Xnb(original), Png(earthy));
    }
    foreach (string suffix in new[] { "z_extras", "SVE_Tilesheet2" })
    {
        string original = Path.Combine(repo, "Stardew Valley Expanded", "[CP] Stardew Valley Expanded", "assets", "Tilesheets", $"{season}_{suffix}.png");
        string earthy = Path.Combine(mods, "[CP] Earthy SVE", "assets", $"{season}_{suffix}.png");
        if (File.Exists(original) && File.Exists(earthy)) Compare(Png(original), Png(earthy));
    }
}

// Record the actual tile cells referenced by Frontier's maps, not entire mixed sprite atlases.
foreach (string path in Directory.EnumerateFiles(Path.Combine(repo, "Frontier Farm", "[CP] Frontier Farm", "Assets"), "*.tmx", SearchOption.AllDirectories))
{
    var map = XDocument.Load(path).Root!;
    var sheets = map.Elements("tileset").Select(s => (First: (uint)s.Attribute("firstgid")!, Name: (string)s.Attribute("name")!, Columns: (int)s.Attribute("columns")!)).ToArray();
    foreach (var layer in map.Elements("layer"))
    {
        var data = layer.Element("data")!;
        uint[] gids;
        if ((string)data.Attribute("encoding") == "csv")
            gids = data.Value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).ToArray();
        else
        {
            using var encoded = new MemoryStream(Convert.FromBase64String(data.Value));
            using Stream decoded = (string)data.Attribute("compression") switch
            { "zlib" => new ZLibStream(encoded, CompressionMode.Decompress), "gzip" => new GZipStream(encoded, CompressionMode.Decompress), _ => encoded };
            using var reader = new BinaryReader(decoded);
            gids = Enumerable.Range(0, (int)layer.Attribute("width")! * (int)layer.Attribute("height")!).Select(_ => reader.ReadUInt32()).ToArray();
        }
        foreach (uint raw in gids)
        {
            uint gid = raw & 0x0fffffff;
            if (gid == 0) continue;
            var sheet = sheets.Last(s => s.First <= gid);
            string stem = sheet.Name.TrimStart('z');
            if (sheet.Name == "untitled tile sheet") stem = "spring_outdoorsTileSheet";
            if (!stem.StartsWith("spring_")) continue;
            int index = (int)(gid - sheet.First);
            foreach (string season in seasons)
            {
                string name = "Maps/" + stem.Replace("spring_", season + "_");
                if (!tiles.TryGetValue(name, out var cells)) tiles[name] = cells = new();
                cells.Add($"{index % sheet.Columns},{index / sheet.Columns}");
            }
        }
    }
}

// Respect the active hand-authored Earthy SVE edits. Do not retint already-covered pixels.
var content = JsonNode.Parse(File.ReadAllText(Path.Combine(mods, "[CP] Earthy SVE", "content.json")), documentOptions: options)!;
foreach (var patch in content["Changes"]!.AsArray())
{
    string target = patch?["Target"]?.GetValue<string>() ?? "";
    if (patch?["Action"]?.GetValue<string>() != "EditImage" || patch["ToArea"] is not JsonObject area) continue;
    foreach (string season in seasons)
    {
        string name = target.Replace("{{season}}", season);
        if (!tiles.ContainsKey(name)) continue;
        if (!protectedAreas.TryGetValue(name, out var areas)) protectedAreas[name] = areas = new();
        areas.Add(new() { ["X"] = (int)area["X"]!, ["Y"] = (int)area["Y"]!, ["Width"] = (int)area["Width"]!, ["Height"] = (int)area["Height"]! });
    }
}

var palette = new Dictionary<string, string>();
foreach (var (from, votes) in counts)
{
    var best = votes.MaxBy(v => v.Value);
    if (best.Key != from && best.Value >= 8 && best.Value >= votes.Values.Sum() * 0.7)
        palette[from.ToString("X6")] = best.Key.ToString("X6");
}
// A colour already present in the Earthy output palette must not be remapped again.
var outputs = palette.Values.ToHashSet();
foreach (string key in palette.Keys.Where(outputs.Contains).ToArray()) palette.Remove(key);
File.WriteAllText(args.Length > 2 && args[2] != "--render" ? args[2] : Path.Combine(repo, "EarthyExtension", "palette.json"), JsonSerializer.Serialize(new { Colours = palette, Tiles = tiles, Protected = protectedAreas }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Learned {palette.Count} high-confidence colour replacements; {tiles.Count} seasonal map textures; {protectedAreas.Values.Sum(a => a.Count)} protected Earthy SVE regions.");

var replacements = palette.ToDictionary(p => Convert.ToUInt32(p.Key, 16), p => Convert.ToUInt32(p.Value, 16));
foreach (uint colour in counts.Keys.SelectMany(c => new[] { c, c | 0x80000000, c | 0xff000000 }))
{
    foreach (bool soften in new[] { false, true })
    {
        uint result = EarthyExtension.Palette.Recolour(colour, replacements, soften);
        if ((result & 0xff000000) != (colour & 0xff000000)) throw new Exception("Alpha changed");
        if ((colour >> 24) == 0 && result != colour) throw new Exception("Transparent pixel changed");
    }
}
foreach (uint output in replacements.Values)
{
    if (EarthyExtension.Palette.Recolour(output | 0xff000000, replacements, false) != (output | 0xff000000))
        throw new Exception("Existing Earthy palette colour was retinted");
}

void Coverage(string name, (int W, int H, uint[] Pixels) image, bool soften)
{
    int changed = image.Pixels.Count(c => EarthyExtension.Palette.Recolour(c, replacements, soften) != c);
    if (changed == 0) throw new Exception("No colour coverage: " + name);
    Console.WriteLine($"{name}: {changed:N0} / {image.Pixels.Length:N0} pixels recoloured; alpha and dimensions preserved");
}
foreach (string building in new[] { "houses", "Barn", "Coop", "Deluxe Barn", "Deluxe Coop", "Stable", "Greenhouse", "Silo", "Shed", "Well", "Mill", "Fish Pond", "Gold Clock", "Junimo Hut", "Slime Hutch" })
    Coverage(building, Xnb(Path.Combine(game, "Content", "Buildings", building + ".xnb")), true);
foreach (string sprite in new[] { "tractor", "garage" })
    Coverage(sprite, Png(Path.Combine(mods, "TractorMod", "assets", sprite + ".png")), true);
var plankAtlas = Xnb(Path.Combine(game, "Content", "Maps", "spring_outdoorsTileSheet.xnb"));
var plankPixels = Enumerable.Range(192, 32).SelectMany(y => Enumerable.Range(176, 64).Select(x => plankAtlas.Pixels[y * plankAtlas.W + x])).ToArray();
Coverage("Plank bridge wood (exact palette)", (64, 32, plankPixels), false);
Console.WriteLine("PASS: transparent pixels, alpha preservation, palette stability and building/tractor coverage.");

if (args.Length > 2 && args[2] == "--render")
{
    string output = args[3];
    bool frontierSide = args.Length > 4 && args[4] == "frontier";
    var xml = XDocument.Load(Path.Combine(repo, "Frontier Farm", "[CP] Frontier Farm", "Assets",
        frontierSide ? "NewLocations" : "Maps", frontierSide ? "FerngillRepublicFrontier.tmx" : "FrontierFarm.tmx")).Root!;
    int width = (int)xml.Attribute("width")!, height = (int)xml.Attribute("height")!;
    var atlases = new List<(uint First, string Name, int Columns, Bitmap Image)>();
    Bitmap FromPixels((int W, int H, uint[] Pixels) data)
    {
        var image = new Bitmap(data.W, data.H, PixelFormat.Format32bppArgb);
        var locked = image.LockBits(new Rectangle(0, 0, data.W, data.H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        byte[] bytes = new byte[data.Pixels.Length * 4];
        for (int i = 0; i < data.Pixels.Length; i++)
        {
            uint c = data.Pixels[i];
            bytes[i * 4] = (byte)(c >> 16); bytes[i * 4 + 1] = (byte)(c >> 8);
            bytes[i * 4 + 2] = (byte)c; bytes[i * 4 + 3] = (byte)(c >> 24);
        }
        Marshal.Copy(bytes, 0, locked.Scan0, bytes.Length); image.UnlockBits(locked);
        return image;
    }
    foreach (var s in xml.Elements("tileset"))
    {
        string name = (string)s.Attribute("name")!;
        if (name == "untitled tile sheet") name = "spring_outdoorsTileSheet";
        string file = Path.GetFileName((string)s.Element("image")!.Attribute("source")!);
        if (!file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) file += ".png";
        string sve = Path.Combine(repo, "Stardew Valley Expanded", "[CP] Stardew Valley Expanded", "assets", "Tilesheets", file);
        string vanilla = Path.Combine(game, "Content", "Maps", Path.GetFileNameWithoutExtension(file) + ".xnb");
        Bitmap image;
        if (File.Exists(sve)) image = new Bitmap(sve);
        else if (File.Exists(vanilla)) image = FromPixels(Xnb(vanilla));
        else
        {
            string match = Directory.EnumerateFiles(Path.Combine(repo, "Frontier Farm"), file, SearchOption.AllDirectories).FirstOrDefault();
            if (match == null) { Console.WriteLine("Skipped nonvisual/missing atlas: " + file); image = new Bitmap((int)s.Element("image")!.Attribute("width")!, (int)s.Element("image")!.Attribute("height")!); }
            else image = new Bitmap(match);
        }
        using (var gfx = Graphics.FromImage(image))
        {
            string earthy = Path.Combine(mods, "[CP] DaisyNiko's Earthy Recolour", "assets", "Maps", file);
            if (File.Exists(earthy))
            {
                using var replacement = new Bitmap(earthy);
                var bounds = new Rectangle(0, 0, replacement.Width, replacement.Height);
                gfx.DrawImage(replacement, bounds, bounds, GraphicsUnit.Pixel);
            }
            foreach (var p in content["Changes"]!.AsArray())
            {
                if (p?["Target"]?.GetValue<string>().Replace("{{season}}", "spring") != "Maps/" + Path.GetFileNameWithoutExtension(file)
                    || p["FromArea"] is not JsonObject from || p["ToArea"] is not JsonObject to) continue;
                string source = p["FromFile"]!.GetValue<string>().Replace("{{season}}", "spring");
                string path = Path.Combine(mods, "[CP] Earthy SVE", source);
                if (!File.Exists(path)) continue;
                using var replacement = new Bitmap(path);
                gfx.DrawImage(replacement, new Rectangle((int)to["X"]!, (int)to["Y"]!, (int)to["Width"]!, (int)to["Height"]!),
                    new Rectangle((int)from["X"]!, (int)from["Y"]!, (int)from["Width"]!, (int)from["Height"]!), GraphicsUnit.Pixel);
            }
        }
        // Apply the installed extension's palette rules for an honest colour-QC preview.
        string assetName = "Maps/" + Path.GetFileNameWithoutExtension(file);
        if (tiles.TryGetValue(assetName, out var cells))
        {
            var locked = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            var bytes = new byte[image.Width * image.Height * 4];
            Marshal.Copy(locked.Scan0, bytes, 0, bytes.Length);
            for (int i = 0; i < bytes.Length; i += 4)
            {
                int x = i / 4 % image.Width, y = i / 4 / image.Width;
                bool cart = assetName.EndsWith("_outdoorsTileSheet") && x >= 128 && x < 144 && y >= 592 && y < 624;
                if (!cart && (!cells.Contains($"{x / 16},{y / 16}") || protectedAreas.TryGetValue(assetName, out var areas)
                    && areas.Any(a => new Rectangle(a["X"], a["Y"], a["Width"], a["Height"]).Contains(x, y)))) continue;
                uint colour = (uint)(bytes[i+2] | bytes[i+1] << 8 | bytes[i] << 16 | bytes[i+3] << 24);
                uint result = EarthyExtension.Palette.Recolour(colour, replacements, cart);
                bytes[i] = (byte)(result >> 16); bytes[i+1] = (byte)(result >> 8); bytes[i+2] = (byte)result;
            }
            Marshal.Copy(bytes, 0, locked.Scan0, bytes.Length); image.UnlockBits(locked);
        }
        atlases.Add(((uint)s.Attribute("firstgid")!, name, (int)s.Attribute("columns")!, image));
    }
    var layers = new List<(string Name, uint[] Gids)>();
    foreach (var layer in xml.Elements("layer"))
    {
        using var ms = new MemoryStream(Convert.FromBase64String(layer.Element("data")!.Value));
        using var z = new ZLibStream(ms, CompressionMode.Decompress);
        using var br = new BinaryReader(z);
        layers.Add(((string)layer.Attribute("name")!, Enumerable.Range(0, width * height).Select(_ => br.ReadUInt32()).ToArray()));
    }
    // Preview the completed bridge on both maps without changing the user's save or unlock state.
    void ApplyMapPatch(string filename, int offsetX, int offsetY)
    {
    var bridgeMap = XDocument.Load(Path.Combine(repo, "Frontier Farm", "[CP] Frontier Farm", filename)).Root!;
    foreach (var layer in bridgeMap.Elements("layer"))
    {
        string layerName = (string)layer.Attribute("name")!;
        var target = layers.FirstOrDefault(l => l.Name == layerName);
        if (target.Gids == null) continue;
        using var ms = new MemoryStream(Convert.FromBase64String(layer.Element("data")!.Value));
        using var z = new ZLibStream(ms, CompressionMode.Decompress);
        using var br = new BinaryReader(z);
        for (int py = 0; py < (int)bridgeMap.Attribute("height")!; py++)
        {
            for (int px = 0; px < (int)bridgeMap.Attribute("width")!; px++)
            {
                uint raw = br.ReadUInt32(), gid = raw & 0x0fffffff;
                uint converted = 0;
                if (gid > 0)
                {
                    var sheet = bridgeMap.Elements("tileset").Last(s => (uint)s.Attribute("firstgid")! <= gid);
                    string file = Path.GetFileName((string)sheet.Element("image")!.Attribute("source")!);
                    var original = xml.Elements("tileset").First(s => Path.GetFileName((string)s.Element("image")!.Attribute("source")!) == file);
                    converted = gid - (uint)sheet.Attribute("firstgid")! + (uint)original.Attribute("firstgid")! | (raw & 0xe0000000);
                }
                int tx = px + offsetX, ty = py + offsetY;
                if (tx < width && ty < height) target.Gids[ty * width + tx] = converted;
            }
        }
    }
    }
    ApplyMapPatch("Assets/MapPatches/FrontierFarm_Fixed_Bridge.tmx", frontierSide ? 151 : 6, frontierSide ? 29 : 39);
    var frontierContent = JsonNode.Parse(File.ReadAllText(Path.Combine(repo, "Frontier Farm", "[CP] Frontier Farm", "content.json")), documentOptions: options)!;
    string renderedMapName = frontierSide ? "Maps/Custom_FerngillRepublicFrontier" : "Maps/Farm_FrontierFarm";
    foreach (var patch in frontierContent["Changes"]!.AsArray())
    {
        string source = patch?["FromFile"]?.GetValue<string>() ?? "";
        if (!source.Contains("FrontierFarm_Minecart") || patch?["Target"]?.GetValue<string>() != renderedMapName || patch["ToArea"] is not JsonObject area) continue;
        ApplyMapPatch(source, (int)area["X"]!, (int)area["Y"]!);
    }
    bool NativeFence(uint raw)
    {
        uint gid = raw & 0x0fffffff; if (gid == 0) return false;
        var a = atlases.Last(a => a.First <= gid); int n = (int)(gid - a.First);
        return a.Name == "spring_outdoorsTileSheet" && n is 358 or 359 or 360 or 361 or 383 or 384 or 385 or 386 or 409 or 411 or 434 or 436
            || a.Name == "zspring_town" && n is 739 or 740 or 771 or 772 or 800 or 801 or 802 or 803 or 804 or 832 or 833 or 834 or 835 or 836 or 864 or 866 or 867 or 868 or 896 or 897 or 898 or 899 or 900 or 928 or 929 or 930;
    }
    var fences = layers.First(l => l.Name == "Buildings").Gids.Select((gid, index) => (gid, index)).Where(p => NativeFence(p.gid)).Select(p => (X: p.index % width, Y: p.index / width)).ToHashSet();
    using var canvas = new Bitmap(width * 16, height * 16);
    using var drawing = Graphics.FromImage(canvas);
    drawing.Clear(Color.FromArgb(32, 39, 34));
    drawing.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
    drawing.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
    void DrawLayer((string Name, uint[] Gids) layer)
    {
        if (layer.Name == "Paths") return;
        for (int i = 0; i < layer.Gids.Length; i++)
        {
            uint raw = layer.Gids[i], gid = raw & 0x0fffffff; if (gid == 0) continue;
            if ((layer.Name.StartsWith("Buildings") || layer.Name.StartsWith("Front") || layer.Name.StartsWith("AlwaysFront")) && NativeFence(raw)) continue;
            var atlas = atlases.Last(a => a.First <= gid); int index = (int)(gid - atlas.First);
            var source = new Rectangle(index % atlas.Columns * 16, index / atlas.Columns * 16, 16, 16);
            if (source.Bottom > atlas.Image.Height || source.Right > atlas.Image.Width) continue;
            if ((raw & 0xe0000000) == 0) drawing.DrawImage(atlas.Image, new Rectangle(i % width * 16, i / width * 16, 16, 16), source, GraphicsUnit.Pixel);
            else
            {
                using var tile = atlas.Image.Clone(source, PixelFormat.Format32bppArgb);
                if ((raw & 0x20000000) != 0) tile.RotateFlip(RotateFlipType.Rotate90FlipX);
                if ((raw & 0x80000000) != 0) tile.RotateFlip(RotateFlipType.RotateNoneFlipX);
                if ((raw & 0x40000000) != 0) tile.RotateFlip(RotateFlipType.RotateNoneFlipY);
                drawing.DrawImage(tile, new Rectangle(i % width * 16, i / width * 16, 16, 16), new Rectangle(0, 0, 16, 16), GraphicsUnit.Pixel);
            }
        }
    }
    foreach (var layer in layers.Where(l => l.Name.StartsWith("Back") || l.Name.StartsWith("Buildings"))) DrawLayer(layer);
    string sveFence = Path.Combine(repo, "Stardew Valley Expanded", "[CP] Stardew Valley Expanded", "assets", "Recolors", "Fences", "default", "Fence1_spring.png");
    using var fenceSprite = File.Exists(sveFence) ? new Bitmap(sveFence) : FromPixels(Xnb(Path.Combine(game, "Content", "LooseSprites", "Fence1.xnb")));
    var guide = new Dictionary<int, int> { [0]=5,[10]=9,[100]=10,[1000]=3,[500]=5,[1010]=8,[1100]=6,[1500]=3,[600]=0,[510]=2,[110]=7,[1600]=0,[1610]=4,[1510]=2,[1110]=7,[610]=4 };
    foreach (var f in fences.OrderBy(f => f.Y))
    {
        int sum = (fences.Contains((f.X + 1, f.Y)) ? 10 : 0) + (fences.Contains((f.X - 1, f.Y)) ? 100 : 0)
            + (fences.Contains((f.X, f.Y - 1)) ? 500 : 0) + (fences.Contains((f.X, f.Y + 1)) ? 1000 : 0);
        int n = guide[sum];
        drawing.DrawImage(fenceSprite, new Rectangle(f.X * 16, f.Y * 16 - 16, 16, 32), new Rectangle(n * 16 % fenceSprite.Width, n * 16 / fenceSprite.Width * 32, 16, 32), GraphicsUnit.Pixel);
    }
    foreach (var layer in layers.Where(l => l.Name.StartsWith("Front") || l.Name.StartsWith("AlwaysFront"))) DrawLayer(layer);
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    canvas.Save(output, ImageFormat.Png);
    File.WriteAllText(Path.ChangeExtension(output, ".json"), JsonSerializer.Serialize(fences.OrderBy(f => f.Y).ThenBy(f => f.X).Select(f => new { f.X, f.Y }), new JsonSerializerOptions { WriteIndented = true }));
    foreach (var atlas in atlases) atlas.Image.Dispose();
    Console.WriteLine($"Rendered {width}x{height} map with {fences.Count} placed fences: {output}");
}

