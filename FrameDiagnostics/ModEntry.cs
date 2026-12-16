using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace FrameDiagnostics;

public sealed class Config
{
    public bool Enabled { get; set; } = true;
    /// <summary>A frame longer than this counts as a hitch. 60 FPS is 16.7 ms; 33 ms is two dropped frames.</summary>
    public double HitchThresholdMs { get; set; } = 33;
    /// <summary>Also write each hitch to the SMAPI log (TRACE level).</summary>
    public bool LogHitchesToSmapi { get; set; } = true;
}

public sealed class ModEntry : Mod
{
    private Config Settings;
    private readonly Stopwatch Clock = Stopwatch.StartNew();
    private readonly object Gate = new();
    private readonly Dictionary<string, double> PendingLoads = new();

    private FrameWindow Window = new();
    private double WindowStart = -1, UpdateStart, DrawStart, LoadedAt;
    private int Gc0, Gc1, Gc2;

    private SessionStats Stats;
    private StreamWriter HitchCsv, LoadCsv;
    private string SessionDir;
    private int SecondsSinceFlush;

    public override void Entry(IModHelper helper)
    {
        Settings = helper.ReadConfig<Config>();
        if (!Settings.Enabled) { Monitor.Log("Disabled in config.json.", LogLevel.Info); return; }

        helper.Events.Content.AssetRequested += OnAssetRequested;
        helper.Events.Content.AssetReady += OnAssetReady;
        helper.Events.Content.AssetsInvalidated += OnInvalidated;
        helper.Events.GameLoop.UpdateTicking += OnUpdateTicking;
        helper.Events.GameLoop.UpdateTicked += (_, _) => Window.UpdateMs = Now() - UpdateStart;
        helper.Events.Display.Rendering += (_, _) => DrawStart = Now();
        helper.Events.Display.Rendered += (_, _) => Window.DrawMs += Now() - DrawStart;
        helper.Events.Player.Warped += (_, e) => { if (e.IsLocalPlayer) Window.Warped = true; };
        helper.Events.GameLoop.TimeChanged += (_, _) => Window.TimeChanged = true;
        helper.Events.GameLoop.SaveLoaded += OnSaveLoaded;
        helper.Events.GameLoop.OneSecondUpdateTicked += OnSecond;
        helper.Events.GameLoop.Saved += (_, _) => Flush();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Flush();

        helper.ConsoleCommands.Add("frame_report", "Write the Frame Diagnostics summary now and print where it is.", (_, _) =>
        {
            if (Stats == null) { Monitor.Log("No session yet; load a save first.", LogLevel.Info); return; }
            Flush();
            Monitor.Log(Stats.Render(Settings.HitchThresholdMs), LogLevel.Info);
            Monitor.Log($"Files: {SessionDir}", LogLevel.Info);
        });
        helper.ConsoleCommands.Add("frame_threshold", "frame_threshold <ms>: change the hitch threshold for this session.", (_, args) =>
        {
            if (args.Length == 1 && double.TryParse(args[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ms) && ms > 0)
            { Settings.HitchThresholdMs = ms; Helper.WriteConfig(Settings); Monitor.Log($"Hitch threshold set to {ms} ms.", LogLevel.Info); }
            else Monitor.Log($"Current threshold: {Settings.HitchThresholdMs} ms. Usage: frame_threshold 50", LogLevel.Info);
        });
    }

    private double Now() => Clock.Elapsed.TotalMilliseconds;

    private void OnSaveLoaded(object sender, SaveLoadedEventArgs e)
    {
        LoadedAt = Now();
        if (Stats != null) return; // one session per game launch, across saves
        Stats = new SessionStats();
        SessionDir = Path.Combine(Helper.DirectoryPath, "logs", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(SessionDir);
        HitchCsv = new StreamWriter(Path.Combine(SessionDir, "hitches.csv"));
        HitchCsv.WriteLine(Classifier.HitchHeader);
        LoadCsv = new StreamWriter(Path.Combine(SessionDir, "asset-loads.csv"));
        LoadCsv.WriteLine("clock,secondsSinceLoad,location,asset,ms,duringHitch");
        Monitor.Log($"Recording frame hitches over {Settings.HitchThresholdMs} ms to {SessionDir}", LogLevel.Info);
    }

    private void OnAssetRequested(object sender, AssetRequestedEventArgs e)
    {
        string name = e.NameWithoutLocale.Name;
        lock (Gate) PendingLoads.TryAdd(name, Now());
    }

    private void OnAssetReady(object sender, AssetReadyEventArgs e)
    {
        string name = e.NameWithoutLocale.Name;
        lock (Gate)
        {
            if (!PendingLoads.Remove(name, out double start)) return;
            if (Context.IsWorldReady) Window.Loads.Add(new AssetLoad(name, Now() - start));
        }
    }

    private void OnInvalidated(object sender, AssetsInvalidatedEventArgs e)
    {
        if (!Context.IsWorldReady) return;
        lock (Gate) Window.Invalidated.AddRange(e.NamesWithoutLocale.Select(n => n.Name));
    }

    private void OnUpdateTicking(object sender, UpdateTickingEventArgs e)
    {
        double now = Now();
        if (WindowStart >= 0 && Stats != null) Close(now);

        lock (Gate)
        {
            // Drop requests that never completed (missing assets, failed loads).
            if (PendingLoads.Count > 0)
                foreach (var stale in PendingLoads.Where(p => now - p.Value > 10_000).Select(p => p.Key).ToList()) PendingLoads.Remove(stale);
            Window = new FrameWindow();
        }
        WindowStart = UpdateStart = now;
        Gc0 = GC.CollectionCount(0); Gc1 = GC.CollectionCount(1); Gc2 = GC.CollectionCount(2);
    }

    private void Close(double now)
    {
        var w = Window;
        w.GapMs = now - WindowStart;
        // Skip loading screens, the overnight save, pause/unfocus, and other non-gameplay frames.
        if (!Context.IsWorldReady || Game1.newDay || !Game1.game1.IsActive || w.GapMs > 5_000) return;

        int g2 = GC.CollectionCount(2), g1 = GC.CollectionCount(1), g0 = GC.CollectionCount(0);
        w.Gen2 = g2 - Gc2; w.Gen1 = g1 - Gc1 - w.Gen2; w.Gen0 = g0 - Gc0 - (g1 - Gc1);
        w.SecondsSinceLoad = (now - LoadedAt) / 1000;
        w.Location = Game1.currentLocation?.NameOrUniqueName ?? "";
        w.TileX = Game1.player.TilePoint.X; w.TileY = Game1.player.TilePoint.Y;
        w.Moving = Game1.player.isMoving();
        w.MenuOpen = Game1.activeClickableMenu != null;
        w.EventUp = Game1.eventUp;

        bool hitch = w.GapMs > Settings.HitchThresholdMs;
        Stats.AddFrame(w, hitch);

        var clock = DateTime.Now;
        foreach (var l in w.Loads)
            LoadCsv.WriteLine($"{clock:HH:mm:ss.fff},{w.SecondsSinceLoad:0.0},{Classifier.Csv(w.Location)},{Classifier.Csv(l.Name)},{l.Ms:0.00},{(hitch ? 1 : 0)}");
        if (!hitch) return;

        HitchCsv.WriteLine(Classifier.HitchRow(clock, w));
        if (Settings.LogHitchesToSmapi)
            Monitor.Log($"Hitch {w.GapMs:0} ms [{Classifier.Cause(w)}] update {w.UpdateMs:0} / draw {w.DrawMs:0} / other {w.OtherMs:0} at {w.Location} ({w.TileX},{w.TileY})" +
                        (w.Moving ? " walking" : "") + (w.Loads.Count > 0 ? $"; loaded {w.Loads.Count}: {string.Join(", ", w.Loads.OrderByDescending(l => l.Ms).Take(4).Select(l => $"{l.Name} {l.Ms:0}ms"))}" : "") +
                        (w.Invalidated.Count > 0 ? $"; invalidated {w.Invalidated.Count}" : "") + (w.Gen2 > 0 ? "; full GC" : ""));
    }

    private void OnSecond(object sender, OneSecondUpdateTickedEventArgs e)
    {
        if (Stats == null || ++SecondsSinceFlush < 60) return;
        Flush();
    }

    private void Flush()
    {
        if (Stats == null) return;
        SecondsSinceFlush = 0;
        try
        {
            HitchCsv.Flush();
            LoadCsv.Flush();
            File.WriteAllText(Path.Combine(SessionDir, "summary.txt"), Stats.Render(Settings.HitchThresholdMs));
        }
        catch (Exception ex) { Monitor.Log($"Could not write diagnostics: {ex.Message}", LogLevel.Warn); }
    }
}
