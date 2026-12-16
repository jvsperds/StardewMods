using FrameDiagnostics;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
static FrameWindow W(double gap, double update = 5, double draw = 5) => new() { GapMs = gap, UpdateMs = update, DrawMs = draw, Location = "Farm" };

var load = W(80); load.Loads.Add(new AssetLoad("Characters/Abigail", 40)); load.Loads.Add(new AssetLoad("Maps/spring_outdoors", 12.5));
Check(Classifier.Cause(load) == "asset-load", "asset load not detected");
var warp = W(200); warp.Warped = true; warp.Loads.Add(new AssetLoad("x", 1));
Check(Classifier.Cause(warp) == "warp", "warp should take priority");
var inv = W(60); inv.Invalidated.Add("Maps/winter_outdoorsTileSheet");
Check(Classifier.Cause(inv) == "invalidation", "invalidation not detected");
var gc = W(70); gc.Gen2 = 1; Check(Classifier.Cause(gc) == "gc-full", "full GC not detected");
var tc = W(50); tc.TimeChanged = true; Check(Classifier.Cause(tc) == "time-change", "time change not detected");
Check(Classifier.Cause(W(60, 5, 5)) == "gpu-or-present", "present wait not detected");
Check(Classifier.Cause(W(60, 45, 5)) == "update-cpu", "update CPU not detected");
Check(Classifier.Cause(W(60, 5, 45)) == "draw-cpu", "draw CPU not detected");

var row = Classifier.HitchRow(new DateTime(2026, 12, 16, 9, 0, 0), load);
Check(row.Split(',')[2] == "asset-load" && row.Contains("Characters/Abigail (40.0ms) | Maps/spring_outdoors (12.5ms)"), "CSV row wrong: " + row);
Check(Classifier.Csv("a,b") == "\"a,b\"" && Classifier.Csv("plain") == "plain" && Classifier.Csv("x,\"y\"") == "\"x,\"\"y\"\"\"", "CSV escaping wrong");

var stats = new SessionStats();
for (int i = 0; i < 600; i++) stats.AddFrame(W(16.7), false);
stats.AddFrame(load, true); stats.AddFrame(gc, true);
Check(stats.Frames == 602 && stats.Hitches == 2, "frame/hitch counts wrong");
var text = stats.Render(33);
Check(text.Contains("asset-load") && text.Contains("gc-full") && text.Contains("Characters/Abigail") && text.Contains("in-hitch 1"), "summary missing data:\n" + text);
Console.WriteLine(text);
Console.WriteLine("PASS: cause priority, CSV rows/escaping, session totals and summary.");
