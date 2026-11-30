using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MacroHub;

public enum SettingKind { Int, Text, Key, Color, Choice, Path, Bool, Hotkey }   // Hotkey: keyboard keys only

/// One setting. Hidden = stored but not on the settings page (calibration data, mode...).
/// Advanced = only shown when "Show advanced" is on. Int settings use Min/Max for the slider and validation.
public sealed record SettingDef(string Key, string Group, string Label, string Default,
    SettingKind Kind = SettingKind.Int, string Help = "", string Options = "", bool Hidden = false,
    bool Advanced = false, int Min = 0, int Max = 60000, string Unit = "");

/// Where MacroHub keeps its data. %LocalAppData%\MacroHub survives app updates; a "portable.txt" file next to
/// the exe keeps everything in a "data" folder beside it instead. MACROHUB_DATA overrides both (tests).
public static class Paths
{
    public static string Root { get; set; } = Resolve();

    static string Resolve()
    {
        var env = Environment.GetEnvironmentVariable("MACROHUB_DATA");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        if (File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, "portable.txt")))
            return System.IO.Path.Combine(AppContext.BaseDirectory, "data");
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MacroHub");
    }

    public static string AppFile => System.IO.Path.Combine(Root, "app.json");
    public static string Logs => System.IO.Path.Combine(Root, "logs");
    public static string Profiles(string macroId) => System.IO.Path.Combine(Root, "macros", macroId, "profiles");

    /// v3 kept settings in a "settings" folder next to the exe; read once to migrate.
    public static string LegacyDir => System.IO.Path.Combine(AppContext.BaseDirectory, "settings");
}

/// A set of settings saved as JSON. Unknown keys found in the file are kept (forward/backward compatible).
public sealed class SettingsStore
{
    readonly Dictionary<string, string> _v = new();
    readonly object _lock = new();

    public string FilePath { get; private set; }
    public IReadOnlyList<SettingDef> Defs { get; }

    public SettingsStore(string path, IReadOnlyList<SettingDef> defs, string? legacyPath = null)
    {
        FilePath = path;
        Defs = defs;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        var saved = ReadFile(File.Exists(path) ? path : legacyPath);
        foreach (var (k, v) in saved) _v[k] = v;
        foreach (var d in defs)
            if (!_v.TryGetValue(d.Key, out var s) || Validate(d, s) != null) _v[d.Key] = d.Default;
        Save();
    }

    static Dictionary<string, string> ReadFile(string? path)
    {
        if (path == null || !File.Exists(path)) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new(); }
        catch
        {
            File.Copy(path, path + ".bak", true);   // keep a damaged file instead of silently losing it
            return new();
        }
    }

    public string Str(string key) { lock (_lock) return _v.TryGetValue(key, out var v) ? v : ""; }
    public int Int(string key) => int.TryParse(Str(key), out var i) ? i : 0;
    public bool Bool(string key) => Str(key) == "1";
    public string Get(string key, string fallback) { lock (_lock) return _v.TryGetValue(key, out var v) ? v : fallback; }

    public void Set(string key, string value) { SetNoSave(key, value); Save(); }
    public void SetNoSave(string key, string value) { lock (_lock) _v[key] = value; }

    public Dictionary<string, string> Snapshot() { lock (_lock) return new(_v); }

    public void Save()
    {
        string json;
        lock (_lock) json = JsonSerializer.Serialize(_v, new JsonSerializerOptions { WriteIndented = true });
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, FilePath, true);   // write-then-rename: a crash never leaves a half-written file
    }

    public void MoveTo(string path) { FilePath = path; Save(); }

    /// null = valid, otherwise a short reason.
    public static string? Validate(SettingDef d, string v) => d.Kind switch
    {
        SettingKind.Int => !int.TryParse(v, out var i) ? "must be a whole number"
            : i < d.Min || i > d.Max ? $"must be between {d.Min} and {d.Max}" : null,
        SettingKind.Bool => v is "0" or "1" ? null : "must be on or off",
        SettingKind.Key => (v == "" && d.Default == "") || Input.TryVk(v, out _) ? null : "unknown key (examples: F6, S, Space, LButton)",
        // global hotkeys: a mouse button would fire on every click, and Windows reserves F12
        SettingKind.Hotkey => v == "" && d.Default == "" ? null
            : v.Equals("F12", StringComparison.OrdinalIgnoreCase) ? "F12 is reserved by Windows and can't be a hotkey; pick another key"
            : !Input.TryVk(v, out _) ? "unknown key (examples: F6, F9, Home, Insert)"
            : Input.IsMouse(v) ? "must be a keyboard key, not a mouse button" : null,
        SettingKind.Color => v == "" || Screen.TryParseColor(v, out _) ? null : "must look like #20C040",
        SettingKind.Choice => d.Options.Split('|').Contains(v) ? null : "must be one of: " + d.Options.Replace("|", ", "),
        SettingKind.Path => PathError(v),
        _ => null,
    };

    static string? PathError(string v)
    {
        try { Engine.ParsePath(v); return null; }
        catch (Exception e) { return e.Message; }
    }
}

/// Named configuration profiles for one macro: macros\<id>\profiles\<name>.json.
public sealed class ProfileManager
{
    static readonly Regex NameRx = new(@"^[\w\- ]{1,32}$");
    readonly string _dir;
    readonly IReadOnlyList<SettingDef> _defs;

    public ProfileManager(string macroId, IReadOnlyList<SettingDef> defs)
    {
        _dir = Paths.Profiles(macroId);
        _defs = defs;
        Directory.CreateDirectory(_dir);
        if (Names.Count == 0)
        {
            // first run: bring over v3 settings (settings\<id>.json next to the exe) if there are any
            var legacy = System.IO.Path.Combine(Paths.LegacyDir, macroId + ".json");
            _ = new SettingsStore(FileFor("Default"), defs, File.Exists(legacy) ? legacy : null);
        }
    }

    public IReadOnlyList<string> Names =>
        Directory.GetFiles(_dir, "*.json").Select(f => System.IO.Path.GetFileNameWithoutExtension(f)).OrderBy(n => n).ToList();

    string FileFor(string name) => System.IO.Path.Combine(_dir, name + ".json");

    public static string? NameError(string name) =>
        NameRx.IsMatch(name.Trim()) ? null : "Use 1-32 letters, numbers, spaces, - or _.";

    public SettingsStore Open(string name) =>
        new(FileFor(Names.Contains(name) ? name : Names.FirstOrDefault() ?? "Default"), _defs);

    public string Create(string name, Dictionary<string, string>? values = null)
    {
        name = name.Trim();
        if (NameError(name) is { } err) throw new ArgumentException(err);
        if (Names.Contains(name, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException($"A profile called '{name}' already exists.");
        var s = new SettingsStore(FileFor(name), _defs);
        if (values != null)
        {
            foreach (var (k, v) in values) s.SetNoSave(k, v);
            s.Save();
        }
        return name;
    }

    public void Rename(string from, string to)
    {
        to = to.Trim();
        if (NameError(to) is { } err) throw new ArgumentException(err);
        if (Names.Contains(to, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException($"A profile called '{to}' already exists.");
        File.Move(FileFor(from), FileFor(to));
    }

    public void Delete(string name)
    {
        if (Names.Count <= 1) throw new InvalidOperationException("You can't delete the last profile.");
        File.Delete(FileFor(name));
    }

    public static void Export(SettingsStore s, string file) =>
        File.WriteAllText(file, JsonSerializer.Serialize(s.Snapshot(), new JsonSerializerOptions { WriteIndented = true }));

    /// Reads a settings file and returns only the values that are valid for these settings.
    public static Dictionary<string, string> Import(string file, IReadOnlyList<SettingDef> defs, out List<string> rejected)
    {
        rejected = new();
        Dictionary<string, string> raw;
        try { raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? new(); }
        catch (Exception e) { throw new InvalidDataException("This isn't a MacroHub settings file: " + e.Message); }
        var ok = new Dictionary<string, string>();
        foreach (var d in defs)
            if (raw.TryGetValue(d.Key, out var v))
            {
                if (SettingsStore.Validate(d, v) == null) ok[d.Key] = v;
                else rejected.Add(d.Label);
            }
        if (ok.Count == 0) throw new InvalidDataException("The file has no settings for this macro.");
        return ok;
    }
}

/// Global app settings (not per macro).
static class AppSettings
{
    public static readonly SettingDef[] Defs =
    {
        new("StartStopKey", "Global hotkeys", "Start / stop", "F6", SettingKind.Hotkey),
        new("PauseKey", "Global hotkeys", "Pause / resume", "F7", SettingKind.Hotkey),
        new("CaptureKey", "Global hotkeys", "Extra capture key (optional)", "", SettingKind.Hotkey,
            "The start/stop key (F6) already captures while you calibrate. Set this only if you want a second key for it."),
        new("EmergencyKey", "Global hotkeys", "Emergency stop", "F8", SettingKind.Hotkey,
            "Stops everything and releases every key and mouse button."),

        new("Theme", "Appearance", "Theme", "Dark", SettingKind.Choice, "", "Dark|Midnight"),
        new("Accent", "Appearance", "Accent colour", "Amber", SettingKind.Choice, "", "Amber|Blue|Teal|Violet|Rose"),
        new("Motion", "Appearance", "Animations", "System", SettingKind.Choice,
            "System follows Windows' \"Animation effects\" setting.", "System|On|Off"),

        new("StartMinimized", "Startup", "Start minimized to the tray", "0", SettingKind.Bool),
        new("OpenLastMacro", "Startup", "Reopen the last macro on start", "1", SettingKind.Bool),
        new("MinimizeToTray", "Window", "Minimize to the system tray", "1", SettingKind.Bool,
            "The tray icon lets you start, pause and stop without opening the window."),

        new("Toasts", "Notifications", "Show in-app notifications", "1", SettingKind.Bool),
        new("TrayNotifications", "Notifications", "Notify from the tray while hidden", "1", SettingKind.Bool),
        new("LogToFile", "Logging", "Save the activity log to a file", "1", SettingKind.Bool,
            "Daily files in the logs folder. Useful when asking for help."),

        new("CheckForUpdates", "Updates", "Check for updates automatically", "1", SettingKind.Bool,
            "At startup and every 6 hours, from the project's GitHub releases."),
        new("AutoInstallUpdates", "Updates", "Install updates automatically", "1", SettingKind.Bool,
            "Only when MacroHub starts, before any macro runs. Off = you're asked first."),

        new("KeyHoldMs", "Input", "Key / click hold time", "40", Min: 10, Max: 500, Unit: "ms", Advanced: true),
        new("NudgeMouse", "Input", "Nudge the mouse 1 px before clicks", "1", SettingKind.Bool,
            "Roblox can ignore clicks from a mouse that hasn't moved.", Advanced: true),
        new("RequireRobloxFocus", "Roblox", "Only send input while Roblox is focused", "1", SettingKind.Bool,
            "Keep this on. Off sends keys to whatever window is in front.", Advanced: true),
        new("RobloxProcess", "Roblox", "Roblox process name", "RobloxPlayerBeta", SettingKind.Text, Advanced: true),

        new("LastMacro", "State", "", "", SettingKind.Text, Hidden: true),
        new("LastBuild", "State", "", "", SettingKind.Text, Hidden: true),   // first start of a new build: refresh Windows' icon cache
        new("SkipBuild", "State", "", "", SettingKind.Text, Hidden: true),   // a build the user rolled back from: never auto-install it
    };

    public static SettingsStore Load()
    {
        var legacy = System.IO.Path.Combine(Paths.LegacyDir, "hub.json");
        return new SettingsStore(Paths.AppFile, Defs, File.Exists(legacy) ? legacy : null);
    }
}
