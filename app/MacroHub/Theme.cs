using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MacroHub;

/// Swaps the theme brushes at runtime and decides whether to animate (Windows "Animation effects" setting).
static class Theme
{
    static readonly Dictionary<string, (string Accent, string Soft)> Accents = new()
    {
        ["Amber"] = ("#E8A33D", "#3A2E17"),
        ["Violet"] = ("#7C5CFF", "#2A2350"),
        ["Blue"] = ("#3B82F6", "#1B2A45"),
        ["Teal"] = ("#14B8A6", "#143331"),
        ["Rose"] = ("#E8577A", "#3D1F2A"),
    };

    static readonly Dictionary<string, Dictionary<string, string>> Themes = new()
    {
        ["Dark"] = new() { ["Bg"] = "#16171A", ["Surface"] = "#1B1C20", ["Card"] = "#202227", ["Card2"] = "#2A2C32", ["Line"] = "#2E3036" },
        ["Midnight"] = new() { ["Bg"] = "#0C0D0F", ["Surface"] = "#111214", ["Card"] = "#16171A", ["Card2"] = "#1F2024", ["Line"] = "#24262B" },
    };

    public static bool Motion { get; private set; } = true;

    public static void Apply(SettingsStore app)
    {
        var res = Application.Current.Resources;
        var theme = Themes.GetValueOrDefault(app.Str("Theme")) ?? Themes["Dark"];
        foreach (var (key, hex) in theme) res[key] = Brush(hex);
        var (accent, soft) = Accents.GetValueOrDefault(app.Str("Accent"), Accents["Amber"]);
        res["Accent"] = Brush(accent);
        res["AccentSoft"] = Brush(soft);
        var ac = (Color)ColorConverter.ConvertFromString(accent);
        res["OnAccent"] = Brush(0.299 * ac.R + 0.587 * ac.G + 0.114 * ac.B > 150 ? "#1B1B1D" : "#FFFFFF");   // readable text on the accent
        res["HeroGradient"] = Brush(theme["Card"]);   // flat: no gradients
        Motion = app.Str("Motion") switch
        {
            "On" => true,
            "Off" => false,
            _ => SystemParameters.ClientAreaAnimation,
        };
    }

    static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    /// Fades (and slightly slides) an element in. Instant when animations are off.
    public static void FadeIn(UIElement el, double slide = 8, int ms = 180)
    {
        if (!Motion) { el.Opacity = 1; el.RenderTransform = null; return; }
        var t = new TranslateTransform(0, slide);
        el.RenderTransform = t;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slide, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
    }

    /// Gentle pulse for the "running" dot.
    public static void Pulse(UIElement el, bool on)
    {
        if (!on || !Motion) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1; return; }
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(900))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
    }
}
