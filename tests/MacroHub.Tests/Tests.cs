using System.IO;
using MacroHub;
using Xunit;

// Paths.Root is process-wide, so run tests one at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MacroHub.Tests;

/// Gives every test its own empty data folder.
public abstract class TempData : IDisposable
{
    protected readonly string Dir = Path.Combine(Path.GetTempPath(), "macrohub-tests-" + Guid.NewGuid().ToString("N"));
    protected TempData() { Directory.CreateDirectory(Dir); Paths.Root = Dir; }
    public void Dispose() { try { Directory.Delete(Dir, true); } catch { } }
}

public class SettingsTests : TempData
{
    static readonly SettingDef[] Defs =
    {
        new("Delay", "G", "Delay", "100", Min: 0, Max: 1000),
        new("On", "G", "On", "1", SettingKind.Bool),
        new("Key", "G", "Key", "F6", SettingKind.Key),
        new("OptKey", "G", "Optional key", "", SettingKind.Key),
        new("Hot", "G", "Hotkey", "F6", SettingKind.Hotkey),
        new("Col", "G", "Colour", "", SettingKind.Color),
        new("Pick", "G", "Pick", "a", SettingKind.Choice, Options: "a|b"),
        new("Walk", "G", "Walk", "", SettingKind.Path),
    };

    [Theory]
    [InlineData("Delay", "500", true)]
    [InlineData("Delay", "1001", false)]
    [InlineData("Delay", "-1", false)]
    [InlineData("Delay", "abc", false)]
    [InlineData("On", "0", true)]
    [InlineData("On", "yes", false)]
    [InlineData("Key", "LButton", true)]
    [InlineData("Key", "", false)]
    [InlineData("OptKey", "", true)]
    [InlineData("Key", "NotAKey", false)]
    [InlineData("Hot", "F12", false)]                  // reserved by Windows: RegisterHotKey refuses it
    [InlineData("Hot", "LButton", false)]              // a mouse button as a global hotkey fires on every click
    [InlineData("Hot", "F9", true)]
    [InlineData("Key", "LButton", true)]               // fine as an input (the throw button)
    [InlineData("Col", "#20C040", true)]
    [InlineData("Col", "green", false)]
    [InlineData("Pick", "b", true)]
    [InlineData("Pick", "c", false)]
    [InlineData("Walk", "s:1200, wait:100", true)]
    [InlineData("Walk", "s1200", false)]
    public void Validates_values(string key, string value, bool ok) =>
        Assert.Equal(ok, SettingsStore.Validate(Defs.Single(d => d.Key == key), value) == null);

    [Fact]
    public void Creates_defaults_and_persists()
    {
        var file = Path.Combine(Dir, "s.json");
        var s = new SettingsStore(file, Defs);
        Assert.Equal(100, s.Int("Delay"));
        s.Set("Delay", "250");
        Assert.Equal(250, new SettingsStore(file, Defs).Int("Delay"));
    }

    [Fact]
    public void Keeps_unknown_keys_and_replaces_invalid_values()
    {
        var file = Path.Combine(Dir, "s.json");
        File.WriteAllText(file, """{ "Delay": "99999", "FutureSetting": "x" }""");
        var s = new SettingsStore(file, Defs);
        Assert.Equal(100, s.Int("Delay"));            // out of range -> default
        Assert.Equal("x", s.Str("FutureSetting"));     // kept for newer/older versions
    }

    [Fact]
    public void A_hotkey_saved_as_a_mouse_button_is_repaired_on_load()
    {
        var file = Path.Combine(Dir, "s.json");
        File.WriteAllText(file, """{ "Hot": "LButton" }""");
        Assert.Equal("F6", new SettingsStore(file, Defs).Str("Hot"));
    }

    [Fact]
    public void Damaged_file_is_backed_up_not_lost()
    {
        var file = Path.Combine(Dir, "s.json");
        File.WriteAllText(file, "{ not json");
        var s = new SettingsStore(file, Defs);
        Assert.Equal(100, s.Int("Delay"));
        Assert.True(File.Exists(file + ".bak"));
    }

    [Fact]
    public void App_settings_defaults_are_valid()
    {
        foreach (var d in AppSettings.Defs) Assert.Null(SettingsStore.Validate(d, d.Default));
    }
}

public class LogTests : TempData
{
    [Fact]
    public void Old_log_and_crash_files_are_pruned_and_recent_ones_kept()
    {
        string F(string n) => Path.Combine(Dir, n);
        foreach (var n in new[] { "macrohub-2026-01-01.log", "crash-20260101-000000.txt", "macrohub-today.log", "notes.txt" }) File.WriteAllText(F(n), "x");
        File.SetLastWriteTime(F("macrohub-2026-01-01.log"), DateTime.Now.AddDays(-30));
        File.SetLastWriteTime(F("crash-20260101-000000.txt"), DateTime.Now.AddDays(-30));
        File.SetLastWriteTime(F("notes.txt"), DateTime.Now.AddDays(-30));     // not ours: never touched
        Assert.Equal(2, ActivityLog.PruneOldFiles(Dir, TimeSpan.FromDays(14)));
        Assert.True(File.Exists(F("macrohub-today.log")));
        Assert.True(File.Exists(F("notes.txt")));
        Assert.Equal(0, ActivityLog.PruneOldFiles(Path.Combine(Dir, "missing"), TimeSpan.FromDays(14)));
    }
}

public class ProfileTests : TempData
{
    static readonly SettingDef[] Defs = { new("Delay", "G", "Delay", "100", Min: 0, Max: 1000), new("Mode", "S", "Mode", "0", Hidden: true) };

    [Fact]
    public void Starts_with_a_default_profile()
    {
        var pm = new ProfileManager("M", Defs);
        Assert.Equal(new[] { "Default" }, pm.Names);
    }

    [Fact]
    public void Create_rename_delete()
    {
        var pm = new ProfileManager("M", Defs);
        pm.Create("Fast", new Dictionary<string, string> { ["Delay"] = "10" });
        Assert.Equal(10, pm.Open("Fast").Int("Delay"));
        pm.Rename("Fast", "Quick");
        Assert.Contains("Quick", pm.Names);
        Assert.DoesNotContain("Fast", pm.Names);
        Assert.Throws<ArgumentException>(() => pm.Create("quick"));   // case-insensitive duplicate
        Assert.Throws<ArgumentException>(() => pm.Create("bad/name"));
        pm.Delete("Quick");
        Assert.Throws<InvalidOperationException>(() => pm.Delete("Default"));   // never delete the last one
    }

    [Fact]
    public void Migrates_v3_settings_from_next_to_the_exe()
    {
        Directory.CreateDirectory(Paths.LegacyDir);
        var legacy = Path.Combine(Paths.LegacyDir, "LegacyMacro.json");
        File.WriteAllText(legacy, """{ "Delay": "321" }""");
        try { Assert.Equal(321, new ProfileManager("LegacyMacro", Defs).Open("Default").Int("Delay")); }
        finally { File.Delete(legacy); }
    }

    [Fact]
    public void Import_keeps_valid_values_and_reports_invalid_ones()
    {
        var file = Path.Combine(Dir, "in.json");
        File.WriteAllText(file, """{ "Delay": "5000", "Mode": "0", "Junk": "1" }""");
        var ok = ProfileManager.Import(file, new[] { Defs[0], Defs[1], new SettingDef("Other", "G", "Other", "1", Min: 0, Max: 5) }, out var rejected);
        Assert.Equal("0", ok["Mode"]);
        Assert.False(ok.ContainsKey("Delay"));
        Assert.Equal(new[] { "Delay" }, rejected);
    }

    [Fact]
    public void Import_rejects_non_settings_files()
    {
        var file = Path.Combine(Dir, "x.json");
        File.WriteAllText(file, "hello");
        Assert.Throws<InvalidDataException>(() => ProfileManager.Import(file, Defs, out _));
    }

    [Fact]
    public void Export_round_trips()
    {
        var pm = new ProfileManager("M", Defs);
        var s = pm.Open("Default");
        s.Set("Delay", "42");
        var file = Path.Combine(Dir, "out.json");
        ProfileManager.Export(s, file);
        Assert.Equal("42", ProfileManager.Import(file, Defs, out _)["Delay"]);
    }
}

public class RouteAndPathTests
{
    [Fact]
    public void Route_round_trip()
    {
        var r = RouteRecorder.Parse("W+0;W-850;A+900;A-1200");
        Assert.Equal(4, r.Count);
        Assert.True(r[0].Down);
        Assert.Equal(1200, r[3].Ms);
        Assert.Equal("W+0;W-850;A+900;A-1200", RouteRecorder.Serialize(r));
        Assert.Empty(RouteRecorder.Parse(""));
    }

    [Theory]
    [InlineData("W0")]
    [InlineData("W+abc")]
    [InlineData("Nope+10")]
    public void Damaged_route_is_rejected(string s) => Assert.Throws<FormatException>(() => RouteRecorder.Parse(s));

    [Fact]
    public void Walk_path_parses()
    {
        var p = Engine.ParsePath(" s:1200 ,a:300, wait:50 ");
        Assert.Equal(3, p.Count);
        Assert.Equal(("wait", 50), p[2]);
    }
}

public class ScreenTests
{
    static int[] Image(int w, int h) => new int[w * h];

    static void Fill(int[] buf, int w, int x0, int y0, int size, int color)
    {
        for (int y = y0; y < y0 + size; y++)
            for (int x = x0; x < x0 + size; x++) buf[y * w + x] = color;
    }

    [Fact]
    public void Finds_the_centre_of_a_prompt()
    {
        int w = 200, h = 120;
        var buf = Image(w, h);
        Fill(buf, w, 80, 40, 12, 0x8040FF);
        var hit = Screen.FindBlob(buf, w, h, 0x8040FF, 10, 40, (_, _) => false);
        Assert.NotNull(hit);
        Assert.InRange(hit!.Value.X, 84, 88);
        Assert.InRange(hit.Value.Y, 44, 48);
    }

    [Fact]
    public void Ignores_specks_smaller_than_the_minimum()
    {
        int w = 200, h = 120;
        var buf = Image(w, h);
        Fill(buf, w, 10, 10, 2, 0x8040FF);
        Assert.Null(Screen.FindBlob(buf, w, h, 0x8040FF, 10, 40, (_, _) => false));
    }

    [Fact]
    public void Skips_excluded_area()
    {
        int w = 200, h = 120;
        var buf = Image(w, h);
        Fill(buf, w, 80, 40, 12, 0x8040FF);
        Assert.Null(Screen.FindBlob(buf, w, h, 0x8040FF, 10, 40, (x, _) => x >= 70 && x < 100));
    }

    [Fact]
    public void Colour_tolerance()
    {
        Assert.True(Screen.Match(0x20C040, 0x28B848, 10));
        Assert.False(Screen.Match(0x20C040, 0x20C040 + 0x30, 40));
    }

    [Fact]
    public void Fingerprint_tells_views_apart()
    {
        int w = 320, h = 180;
        var dark = Image(w, h);
        var light = Enumerable.Repeat(0xFFFFFF, w * h).ToArray();
        var half = Image(w, h);
        Fill(half, w, 0, 0, 160, 0xFFFFFF);
        var fd = Fingerprint.FromImage(dark, w, h);
        Assert.Equal(100, Fingerprint.Similarity(fd, Fingerprint.FromImage(dark, w, h)));
        Assert.True(Fingerprint.Similarity(fd, Fingerprint.FromImage(light, w, h)) < 5);
        Assert.InRange(Fingerprint.Similarity(fd, Fingerprint.FromImage(half, w, h)), 40, 80);
        Assert.Equal(fd, Fingerprint.Decode(Fingerprint.Encode(fd)));
        Assert.Empty(Fingerprint.Decode("%%%"));
    }
}

public class UpdaterTests
{
    [Theory]
    [InlineData("4.1.0+abc1234", "4.0.0+def5678", true)]    // higher version
    [InlineData("4.0.0+abc1234", "4.1.0+def5678", false)]   // never downgrade
    [InlineData("4.1.0+abc1234", "4.1.0+def5678", true)]    // same version, newer CI build
    [InlineData("4.1.0+abc1234", "4.1.0+abc1234", false)]   // identical
    [InlineData("4.1.0+abc1234", "4.1.0", false)]           // local dev build: don't replace it
    [InlineData("garbage", "4.1.0+abc1234", false)]
    public void Decides_what_is_newer(string remote, string local, bool newer) =>
        Assert.Equal(newer, Updater.IsNewer(remote, local));

    [Fact]
    public void Reads_assets_and_checksums_from_the_release()
    {
        const string json = """
        { "assets": [
          { "name": "version.txt", "browser_download_url": "https://x/version.txt" },
          { "name": "MacroHub.exe", "browser_download_url": "https://x/MacroHub.exe", "digest": "sha256:ABC" },
          { "name": "MacroHub-Setup.exe", "browser_download_url": "https://x/MacroHub-Setup.exe", "digest": null }
        ] }
        """;
        var (versionUrl, info) = Updater.ParseRelease(json);
        Assert.Equal("https://x/version.txt", versionUrl);
        Assert.Equal("https://x/MacroHub.exe", info.ExeUrl);
        Assert.Equal("ABC", info.ExeSha256);
        Assert.Null(info.SetupSha256);
    }

    [Fact]
    public void A_release_without_the_exe_is_rejected() =>
        Assert.Throws<InvalidDataException>(() => Updater.ParseRelease("""{ "assets": [ { "name": "version.txt", "browser_download_url": "u" } ] }"""));
}

public class FischTests
{
    const int White = 0xF0F0F0, Grey = 0x505050, Track = 0x202020, Green = 0x40C060;

    static int[] Row(int w, int barL, int barR, int fish)
    {
        var row = Enumerable.Repeat(Track, w).ToArray();
        for (int x = barL; x <= barR; x++) row[x] = White;
        for (int x = fish - 1; x <= fish + 1; x++) row[x] = Grey;   // 3 px fish line drawn over the bar
        return row;
    }

    [Fact]
    public void Finds_fish_and_bar_on_the_reel_strip()
    {
        var f = Macros.Fisch.DetectReel(Row(401, 100, 220, 160), 401, Grey, White, 20);
        Assert.True(f.HasBar);
        Assert.InRange(f.BarLeft, 0.249, 0.251);
        Assert.InRange(f.BarRight, 0.549, 0.551);
        Assert.InRange(f.Fish!.Value, 0.399, 0.401);
        Assert.True(f.FishInBar);
    }

    [Fact]
    public void No_bar_means_no_reel()
    {
        var f = Macros.Fisch.DetectReel(Enumerable.Repeat(Track, 300).ToArray(), 300, Grey, White, 20);
        Assert.False(f.HasBar);
        Assert.Null(f.Fish);
    }

    [Fact]
    public void Fish_outside_the_bar_is_seen()
    {
        var f = Macros.Fisch.DetectReel(Row(401, 10, 100, 300), 401, Grey, White, 20);
        Assert.False(f.FishInBar);
    }

    [Fact]
    public void Progress_fraction()
    {
        var row = Enumerable.Repeat(Track, 200).ToArray();
        for (int x = 0; x < 150; x++) row[x] = Green;
        Assert.InRange(Macros.Fisch.ProgressFraction(row, 200, Green, 20), 0.74, 0.76);
    }

    /// Physics model of the minigame (bar with momentum, hold pushes right, gravity pulls left) used to tune and
    /// guard the controller. Not the real game: it proves the steering logic, not the in-game result.
    static double Simulate(bool jumpyFish, double barWidth, int seed)
    {
        var rnd = new Random(seed);
        var ctl = new Macros.Fisch.ReelController();
        double pos = 0, vel = 0, fx = 0.5, target = 0.5, t = 0, dt = 1 / 60.0;
        int inside = 0, n = (int)(20 / dt);
        for (int i = 0; i < n; i++)
        {
            t += dt;
            if (!jumpyFish) fx = 0.5 + 0.35 * Math.Sin(t * 1.7) + 0.08 * Math.Sin(t * 5.3);
            else
            {
                if (rnd.NextDouble() < dt * 1.2) target = 0.08 + rnd.NextDouble() * 0.84;
                fx += (target - fx) * Math.Min(1, 3.5 * dt);
            }
            bool hold = ctl.Decide(new Macros.Fisch.ReelFrame(fx, pos, pos + barWidth), (long)(t * 1000));
            vel += (hold ? 2.2 : -2.2) * dt;
            vel *= 0.985;
            pos += vel * dt;
            if (pos < 0) { pos = 0; vel = Math.Max(0, vel); }
            if (pos > 1 - barWidth) { pos = 1 - barWidth; vel = Math.Min(0, vel); }
            if (fx >= pos && fx <= pos + barWidth) inside++;
        }
        return inside / (double)n;
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 3)]
    public void Controller_keeps_the_fish_in_the_bar_in_simulation(bool jumpy, int seed)
    {
        double inside = Simulate(jumpy, 0.3, seed);
        Console.WriteLine($"fish inside the bar {inside:P0} (jumpy {jumpy}, seed {seed})");
        Assert.True(inside > 0.75, $"only {inside:P0} inside");
    }

    [Fact]
    public void Works_without_calibration_and_checks_manual_track_ends()
    {
        var macro = new Macros.Fisch();
        var e = EngineTests.NewEngine(macro, Path.Combine(Path.GetTempPath(), "mh-" + Guid.NewGuid().ToString("N")));
        Assert.Null(macro.CanStart(e, 0));                              // published defaults + automatic track
        e.Cfg.Set("ReelLeftX", "100"); e.Cfg.Set("ReelLeftY", "500"); e.Cfg.Set("ReelLeftColor", "#F1F1F1");
        Assert.Contains("both", macro.CanStart(e, 0));                 // one end only
        e.Cfg.Set("ReelRightX", "120"); e.Cfg.Set("ReelRightY", "500"); e.Cfg.Set("ReelRightColor", "#F1F1F1");
        Assert.Contains("right end", macro.CanStart(e, 0));             // too close together
        e.Cfg.Set("ReelRightX", "600");
        Assert.Null(macro.CanStart(e, 0));
    }

    [Fact]
    public void Automatic_track_follows_the_window_size()
    {
        var (x0, y, w) = Macros.Fisch.AutoTrack(0, 0, 1920, 1080);
        Assert.Equal((579, 923, 763), (x0, y, w));
        var (x1, y1, w1) = Macros.Fisch.AutoTrack(100, 50, 1280, 720);
        Assert.Equal((486, 665, 508), (x1, y1, w1));
    }
}

public class SolsRngTests
{
    [Fact]
    public void Needs_a_valid_item_route_before_starting()
    {
        var macro = new Macros.SolsRng();
        var e = EngineTests.NewEngine(macro, Path.Combine(Path.GetTempPath(), "mh-" + Guid.NewGuid().ToString("N")));
        Assert.Contains("item route 1", macro.CanStart(e, 0));
        e.Cfg.Set("Item1", "W+0;W-1200;D+1200;D-1500");
        Assert.Null(macro.CanStart(e, 0));
        e.Cfg.Set("ObbyRoute", "broken");
        Assert.Contains("ObbyRoute", macro.CanStart(e, 0));
    }
}

public class CatalogTests
{
    [Fact]
    public void Every_shipped_macro_loads()
    {
        foreach (var m in MacroCatalog.Load()) Assert.True(m.Error == null, $"{m.Name}: {m.Error}");
    }

    [Fact]
    public void A_broken_macro_is_reported_not_thrown()
    {
        var m = MacroCatalog.Load("Broken", () => throw new InvalidOperationException("boom"));
        Assert.Null(m.Macro);
        Assert.Equal("boom", m.Error);
    }

    [Fact]
    public void Upgrade_priority_parses_in_order_without_duplicates()
    {
        Assert.Equal(new[] { 2, 1, 4 }, Macros.ThrowFoodForAnimals.ParseOrder(" 2, 1,2 ,4"));
        Assert.Empty(Macros.ThrowFoodForAnimals.ParseOrder(""));
        Assert.Throws<FormatException>(() => Macros.ThrowFoodForAnimals.ParseOrder("1,9"));
        Assert.Throws<FormatException>(() => Macros.ThrowFoodForAnimals.ParseOrder("a"));
    }

    [Fact]
    public void Progression_needs_every_route_for_the_spawn_and_the_shop_setup()
    {
        var macro = new Macros.ThrowFoodForAnimals();
        var e = EngineTests.NewEngine(macro, Path.Combine(Path.GetTempPath(), "mh-" + Guid.NewGuid().ToString("N")));
        var c = e.Cfg;
        foreach (var p in new[] { "Pixel", "Stop" }) { c.Set(p + "X", "1"); c.Set(p + "Y", "1"); c.Set(p + "Color", "#20C040"); }
        Assert.Contains("route", macro.CanStart(e, 2));                        // no routes yet
        foreach (var r in new[] { "Route", "BarToLine", "LineToShop", "ShopToBar" }) c.Set(r + "0", "W+0;W-500");
        Assert.Contains("shop", macro.CanStart(e, 2));                         // upgrades on, shop not calibrated
        c.Set("AutoUpgrade", "0");
        Assert.Null(macro.CanStart(e, 2));
        c.Set("BarBuyColor", "#20C040");                                       // bar buy button without its menu
        Assert.Contains("bar menu", macro.CanStart(e, 2));
        c.Set("BarBuyColor", "");
        c.Set("Spawn", "3");
        Assert.Contains("spawn 4", macro.CanStart(e, 2));                      // routes are per spawn
    }

    [Fact]
    public void Throw_macro_requires_calibration_before_start()
    {
        var macro = new Macros.ThrowFoodForAnimals();
        var e = EngineTests.NewEngine(macro, Path.Combine(Path.GetTempPath(), "mh-" + Guid.NewGuid().ToString("N")));
        Assert.NotNull(macro.CanStart(e, 0));
        Assert.NotNull(macro.CanStart(e, 1));
        e.Cfg.Set("BonusColor", "#8040FF");
        Assert.Null(macro.CanStart(e, 1));
    }
}

public class EngineTests : TempData
{
    sealed class FakeMacro : IGameMacro
    {
        public int Steps;
        public Action<Engine>? OnStep;
        public string? Refuse;
        public string Id => "Fake";
        public string Name => "Fake";
        public string Game => "Test";
        public string Category => "Test";
        public string Glyph => "";
        public string Description => "";
        public string[] Modes { get; } = { "Only" };
        public string[] ModeHelp { get; } = { "" };
        public IReadOnlyList<SettingDef> Settings { get; } = new SettingDef[] { new("Mode", "S", "Mode", "0", Hidden: true) };
        public IReadOnlyList<Calibration> Calibrations { get; } = Array.Empty<Calibration>();
        public IReadOnlyList<Picker> Pickers { get; } = Array.Empty<Picker>();
        public IReadOnlyList<Preset> Presets { get; } = Array.Empty<Preset>();
        public string? CanStart(Engine e, int mode) => Refuse;
        public void Reset() => Steps = 0;
        public void Step(Engine e, int mode) { Interlocked.Increment(ref Steps); OnStep?.Invoke(e); e.Wait(5); }
        public IReadOnlyList<Stat> Stats(int mode) => Array.Empty<Stat>();
        public IReadOnlyList<Stat> Summary(SettingsStore c, int mode) => Array.Empty<Stat>();
        public (string Label, double[] Values) Series(int mode) => ("", Array.Empty<double>());
    }

    internal static Engine NewEngine(IGameMacro m, string dir)
    {
        Directory.CreateDirectory(dir);
        var app = new SettingsStore(Path.Combine(dir, "app.json"), AppSettings.Defs);
        app.Set("RequireRobloxFocus", "0");   // tests have no Roblox window
        return new Engine { Hub = app, Macro = m, Cfg = new SettingsStore(Path.Combine(dir, "m.json"), m.Settings) };
    }

    static bool Until(Func<bool> cond, int ms = 2000)
    {
        var end = DateTime.Now.AddMilliseconds(ms);
        while (DateTime.Now < end) { if (cond()) return true; Thread.Sleep(5); }
        return cond();
    }

    [Fact]
    public void Starts_and_stops_quickly()
    {
        var m = new FakeMacro();
        var e = NewEngine(m, Dir);
        Assert.True(e.Start());
        Assert.True(Until(() => m.Steps > 3));
        var t = DateTime.Now;
        e.Stop();
        Assert.True(Until(() => !e.IsWorkerAlive, 500));
        Assert.True(DateTime.Now - t < TimeSpan.FromMilliseconds(500));
        Assert.Equal(RunState.Stopped, e.State);
    }

    [Fact]
    public void Cannot_run_twice()
    {
        var e = NewEngine(new FakeMacro(), Dir);
        Assert.True(e.Start());
        Assert.False(e.Start());
        e.Stop();
    }

    [Fact]
    public void Pause_holds_the_macro()
    {
        var m = new FakeMacro();
        var e = NewEngine(m, Dir);
        e.Start();
        Assert.True(Until(() => m.Steps > 2));
        e.TogglePause();
        Thread.Sleep(100);
        int paused = m.Steps;
        Thread.Sleep(200);
        Assert.InRange(m.Steps, paused, paused + 1);
        e.TogglePause();
        Assert.True(Until(() => m.Steps > paused + 2));
        e.Stop();
    }

    [Fact]
    public void Refuses_to_start_when_the_macro_says_no()
    {
        var m = new FakeMacro { Refuse = "calibrate first" };
        var e = NewEngine(m, Dir);
        string? logged = null;
        e.Logged += (_, msg) => logged = msg;
        Assert.False(e.Start());
        Assert.Equal("calibrate first", logged);
    }

    [Fact]
    public void An_error_in_a_macro_stops_it_without_crashing()
    {
        var m = new FakeMacro { OnStep = _ => throw new InvalidOperationException("kaboom") };
        var e = NewEngine(m, Dir);
        var errors = new List<string>();
        e.Logged += (lvl, msg) => { if (lvl == LogLevel.Error) lock (errors) errors.Add(msg); };
        e.Start();
        Assert.True(Until(() => e.State == RunState.Stopped && !e.IsWorkerAlive));
        lock (errors) Assert.Contains(errors, x => x.Contains("kaboom"));
    }

    [Fact]
    public void Stop_releases_held_keys()
    {
        var m = new FakeMacro { OnStep = en => { if (en.HeldCount == 0) en.HoldDown("F24"); } };   // F24: no app uses it
        var e = NewEngine(m, Dir);
        e.Start();
        Assert.True(Until(() => e.HeldCount == 1));
        e.Stop();
        Assert.True(Until(() => !e.IsWorkerAlive));
        Assert.Equal(0, e.HeldCount);
    }

    [Fact]
    public void Emergency_stop_works_when_already_stopped()
    {
        var e = NewEngine(new FakeMacro(), Dir);
        e.EmergencyStop();
        Assert.Equal(RunState.Stopped, e.State);
    }
}
