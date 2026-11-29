using System.IO;
using System.Text.Json;

namespace MacroHub;

public enum SettingKind { Int, Text, Key, Color, Choice, Path }

/// One setting. Hidden ones (calibration data, mode) are not shown on the settings page.
public sealed record SettingDef(string Key, string Group, string Label, string Default,
    SettingKind Kind = SettingKind.Int, string Help = "", string Options = "", bool Hidden = false);

/// Settings saved as JSON in a "settings" folder next to the exe (portable).
public sealed class SettingsStore
{
    public static string Dir => System.IO.Path.Combine(AppContext.BaseDirectory, "settings");

    readonly string _path;
    readonly Dictionary<string, string> _v = new();

    public SettingsStore(string name, IReadOnlyList<SettingDef> defs)
    {
        Directory.CreateDirectory(Dir);
        _path = System.IO.Path.Combine(Dir, name + ".json");
        Dictionary<string, string>? saved = null;
        if (File.Exists(_path))
        {
            try { saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_path)); }
            catch { File.Copy(_path, _path + ".bak", true); }   // keep a corrupt file instead of losing it
        }
        foreach (var d in defs)
            _v[d.Key] = saved != null && saved.TryGetValue(d.Key, out var s) && Validate(d, s) == null ? s : d.Default;
        Save();
    }

    public string Str(string key) => _v[key];
    public int Int(string key) => int.TryParse(_v[key], out var i) ? i : 0;

    public void Set(string key, string value) { _v[key] = value; Save(); }
    public void SetNoSave(string key, string value) => _v[key] = value;

    public void Save() =>
        File.WriteAllText(_path, JsonSerializer.Serialize(_v, new JsonSerializerOptions { WriteIndented = true }));

    /// null = valid, otherwise a short reason.
    public static string? Validate(SettingDef d, string v) => d.Kind switch
    {
        SettingKind.Int => int.TryParse(v, out var i) && i >= 0 ? null : "must be a whole number (0 or more)",
        SettingKind.Key => (v == "" && d.Default == "") || Input.TryVk(v, out _) ? null : "unknown key (examples: F6, s, Space, LButton)",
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

static class HubSettings
{
    public static readonly SettingDef[] Defs =
    {
        new("StartStopKey", "Hub hotkeys", "Start / stop", "F6", SettingKind.Key),
        new("PauseKey", "Hub hotkeys", "Pause / resume", "F7", SettingKind.Key),
        new("ExitKey", "Hub hotkeys", "Close the app", "F8", SettingKind.Key),
        new("KeyHoldMs", "Input", "Key / click hold time (ms)", "40"),
        new("NudgeMouse", "Input", "Nudge mouse 1px before clicks", "1", Help: "1 = on. Roblox can ignore clicks from a still mouse."),
        new("RequireRobloxFocus", "Roblox", "Only act while Roblox is focused", "1", Help: "1 = on, 0 = off"),
        new("RobloxProcess", "Roblox", "Roblox process name", "RobloxPlayerBeta", SettingKind.Text),
    };
}
