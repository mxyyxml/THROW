namespace MacroHub;

/// Every macro MacroHub ships. To add a game: write a class implementing IGameMacro in Macros\ and list it here.
/// A macro that fails to construct or has a broken definition is shown as "Unavailable" instead of crashing the app.
public static class MacroCatalog
{
    static readonly (string Name, Func<IGameMacro> Create)[] All =
    {
        ("Throw Food For Animals", () => new Macros.ThrowFoodForAnimals()),
        ("Fisch", () => new Macros.Fisch()),
        ("Sol's RNG", () => new Macros.SolsRng()),
    };

    public static List<LoadedMacro> Load() => All.Select(a => Load(a.Name, a.Create)).ToList();

    public static LoadedMacro Load(string name, Func<IGameMacro> create)
    {
        try
        {
            var m = create();
            Check(m);
            return new LoadedMacro(m, m.Name, null);
        }
        catch (Exception e)
        {
            return new LoadedMacro(null, name, e.Message);
        }
    }

    /// Catches mistakes in a macro's definition early (duplicate keys, invalid defaults, missing hotkey settings).
    public static void Check(IGameMacro m)
    {
        var keys = new HashSet<string>();
        foreach (var d in m.Settings)
        {
            if (!keys.Add(d.Key)) throw new InvalidOperationException($"Setting '{d.Key}' is defined twice.");
            if (SettingsStore.Validate(d, d.Default) is { } err) throw new InvalidOperationException($"Default of '{d.Key}' is invalid: {err}.");
        }
        if (m.Modes.Length == 0 || m.Modes.Length != m.ModeHelp.Length) throw new InvalidOperationException("Modes and mode help don't match.");
        if (!keys.Contains("Mode")) throw new InvalidOperationException("Missing the hidden 'Mode' setting.");
        foreach (var c in m.Calibrations)
            if (c.HotkeySetting != "" && !keys.Contains(c.HotkeySetting)) throw new InvalidOperationException($"Calibration '{c.Label}' uses unknown setting '{c.HotkeySetting}'.");
        foreach (var p in m.Pickers)
            if (!keys.Contains(p.SettingKey)) throw new InvalidOperationException($"Picker '{p.Label}' uses unknown setting '{p.SettingKey}'.");
        foreach (var p in m.Presets)
            foreach (var (k, v) in p.Values)
            {
                var d = m.Settings.FirstOrDefault(s => s.Key == k) ?? throw new InvalidOperationException($"Preset '{p.Name}' sets unknown '{k}'.");
                if (SettingsStore.Validate(d, v) is { } err) throw new InvalidOperationException($"Preset '{p.Name}': {k} {err}.");
            }
    }
}
