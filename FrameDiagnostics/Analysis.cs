using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FrameDiagnostics;

/// <summary>One asset loaded from disk (not served from cache) inside a frame window.</summary>
public sealed record AssetLoad(string Name, double Ms);

/// <summary>Everything observed between the start of one update tick and the start of the next.</summary>
public sealed class FrameWindow
{
    public double GapMs;
    public double UpdateMs;
    public double DrawMs;
    public double SecondsSinceLoad;
    public string Location = "";
    public int TileX, TileY;
    public bool Moving, Warped, TimeChanged, MenuOpen, EventUp;
    public int Gen0, Gen1, Gen2;
    public readonly List<AssetLoad> Loads = new();
    public readonly List<string> Invalidated = new();

    /// <summary>Time not spent in the game's update or draw: present, vsync, GPU and driver waits.</summary>
    public double OtherMs => Math.Max(0, GapMs - UpdateMs - DrawMs);
}

public static class Classifier
{
    /// <summary>The most likely cause of a hitch, in the order a fix would be attempted.</summary>
    public static string Cause(FrameWindow w)
    {
        if (w.Warped) return "warp";
        if (w.Invalidated.Count > 0) return "invalidation";
        if (w.Loads.Count > 0) return "asset-load";
        if (w.Gen2 > 0) return "gc-full";
        if (w.TimeChanged) return "time-change";
        if (w.Gen0 + w.Gen1 > 0) return "gc-minor";
        if (w.OtherMs > w.UpdateMs + w.DrawMs) return "gpu-or-present";
        return w.UpdateMs >= w.DrawMs ? "update-cpu" : "draw-cpu";
    }

    public static string Csv(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";

    public const string HitchHeader = "clock,secondsSinceLoad,cause,gapMs,updateMs,drawMs,otherMs,location,tileX,tileY,moving,menu,event,timeChanged,gen0,gen1,gen2,loadCount,loadMs,loads,invalidated";

    public static string HitchRow(DateTime clock, FrameWindow w)
    {
        var c = CultureInfo.InvariantCulture;
        string loads = string.Join(" | ", w.Loads.OrderByDescending(l => l.Ms).Select(l => $"{l.Name} ({l.Ms.ToString("0.0", c)}ms)"));
        return string.Join(",",
            clock.ToString("HH:mm:ss.fff", c), w.SecondsSinceLoad.ToString("0.0", c), Cause(w),
            w.GapMs.ToString("0.0", c), w.UpdateMs.ToString("0.0", c), w.DrawMs.ToString("0.0", c), w.OtherMs.ToString("0.0", c),
            Csv(w.Location), w.TileX, w.TileY, w.Moving ? 1 : 0, w.MenuOpen ? 1 : 0, w.EventUp ? 1 : 0, w.TimeChanged ? 1 : 0,
            w.Gen0, w.Gen1, w.Gen2, w.Loads.Count, w.Loads.Sum(l => l.Ms).ToString("0.0", c), Csv(loads), Csv(string.Join(" | ", w.Invalidated)));
    }
}

/// <summary>Running totals for the session summary.</summary>
public sealed class SessionStats
{
    private sealed class AssetTotal { public int Count; public double TotalMs, MaxMs; public int InHitch; }
    private sealed class Bucket { public int Count; public double TotalMs, MaxMs; }

    public long Frames;
    public long Hitches;
    public double WorldSeconds;
    private readonly Dictionary<string, AssetTotal> assets = new();
    private readonly Dictionary<string, Bucket> causes = new();
    private readonly Dictionary<string, Bucket> locations = new();
    private readonly Dictionary<string, int> invalidations = new();
    private readonly List<(double gap, string cause, string where, string detail)> worst = new();

    public void AddFrame(FrameWindow w, bool hitch)
    {
        Frames++;
        WorldSeconds += w.GapMs / 1000;
        foreach (var l in w.Loads)
        {
            if (!assets.TryGetValue(l.Name, out var a)) assets[l.Name] = a = new AssetTotal();
            a.Count++; a.TotalMs += l.Ms; a.MaxMs = Math.Max(a.MaxMs, l.Ms); if (hitch) a.InHitch++;
        }
        foreach (var name in w.Invalidated) invalidations[name] = invalidations.GetValueOrDefault(name) + 1;
        if (!hitch) return;
        Hitches++;
        string cause = Classifier.Cause(w);
        Add(causes, cause, w.GapMs);
        Add(locations, w.Location, w.GapMs);
        string detail = w.Loads.Count > 0 ? string.Join(", ", w.Loads.OrderByDescending(l => l.Ms).Take(3).Select(l => l.Name)) : "";
        worst.Add((w.GapMs, cause, w.Location, detail));
        if (worst.Count > 200) { worst.Sort((a, b) => b.gap.CompareTo(a.gap)); worst.RemoveRange(50, worst.Count - 50); }
    }

    private static void Add(Dictionary<string, Bucket> map, string key, double ms)
    {
        if (!map.TryGetValue(key, out var b)) map[key] = b = new Bucket();
        b.Count++; b.TotalMs += ms; b.MaxMs = Math.Max(b.MaxMs, ms);
    }

    public string Render(double thresholdMs)
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        double minutes = WorldSeconds / 60;
        sb.AppendLine($"Frame Diagnostics summary ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
        sb.AppendLine($"In-world time: {minutes.ToString("0.0", c)} min, frames: {Frames}, hitches (> {thresholdMs} ms): {Hitches}" +
                      (minutes > 0 ? $" = {(Hitches / minutes).ToString("0.0", c)}/min" : ""));
        sb.AppendLine();
        Table(sb, "Hitches by cause", causes);
        Table(sb, "Hitches by location", locations);
        sb.AppendLine("Slowest asset loads (total time spent loading during play)");
        foreach (var (name, a) in assets.OrderByDescending(p => p.Value.TotalMs).Take(40))
            sb.AppendLine($"  {a.TotalMs.ToString("0", c),7} ms total  {a.MaxMs.ToString("0.0", c),7} max  x{a.Count,-4} in-hitch {a.InHitch,-4} {name}");
        sb.AppendLine();
        sb.AppendLine("Most often invalidated assets (each one is reloaded on next use)");
        foreach (var (name, n) in invalidations.OrderByDescending(p => p.Value).Take(25)) sb.AppendLine($"  x{n,-5} {name}");
        sb.AppendLine();
        sb.AppendLine("Worst 25 hitches");
        foreach (var h in worst.OrderByDescending(h => h.gap).Take(25))
            sb.AppendLine($"  {h.gap.ToString("0", c),5} ms  {h.cause,-15} {h.where,-25} {h.detail}");
        return sb.ToString();
    }

    private static void Table(StringBuilder sb, string title, Dictionary<string, Bucket> map)
    {
        var c = CultureInfo.InvariantCulture;
        sb.AppendLine(title);
        foreach (var (key, b) in map.OrderByDescending(p => p.Value.TotalMs))
            sb.AppendLine($"  {b.Count,5} hitches  {(b.TotalMs / b.Count).ToString("0", c),4} ms avg  {b.MaxMs.ToString("0", c),5} ms max  {key}");
        sb.AppendLine();
    }
}
