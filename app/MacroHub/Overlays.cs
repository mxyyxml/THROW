using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacroHub;

public static class AppInfo
{
    public static string Version =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    /// Version plus the git commit it was built from (set by CI via SourceRevisionId).
    public static string Build =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? Version;
}

/// Small always-on-top card at the top of the screen that never takes focus from the game.
/// Used for the calibration countdown and while recording a route.
sealed class CountdownOverlay : Window
{
    readonly TextBlock _big = new() { FontSize = 30, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
    readonly StackPanel _body = new();

    CountdownOverlay(string title, string text)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Foreground = (Brush)FindResource("Txt");

        _body.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold });
        _body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 380, Margin = new Thickness(0, 4, 0, 8), Foreground = (Brush)FindResource("Muted") });
        _body.Children.Add(_big);
        var card = new Border
        {
            Background = (Brush)FindResource("Card"), BorderBrush = (Brush)FindResource("Accent"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(20, 16, 20, 16), Child = _body, Margin = new Thickness(12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = 0.4 },
        };
        Content = card;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(hwnd, -20, (IntPtr)(Native.GetWindowLongPtr(hwnd, -20).ToInt64() | 0x08000000 | 0x80));   // NOACTIVATE | TOOLWINDOW
        };
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - ActualWidth) / 2;
            Top = area.Top + 16;
        };
    }

    /// Counts down, then returns true (capture now). False if cancelled with Esc... or closed.
    public static async Task<bool> Run(string title, string text, int seconds)
    {
        var o = new CountdownOverlay(title, "Move the mouse into the game now. " + text);
        o.Show();
        for (int i = seconds; i > 0; i--)
        {
            if (!o.IsVisible) return false;
            o._big.Text = $"Capturing in {i}…";
            await Task.Delay(1000);
        }
        o.Close();
        await Task.Delay(60);   // make sure the overlay is gone before reading the screen
        return true;
    }

    public static CountdownOverlay Recording(string title, string text, Action stop)
    {
        var o = new CountdownOverlay("● " + title, text);
        o._big.Text = "Recording";
        o._big.Foreground = (Brush)o.FindResource("Red");
        var btn = new Button { Content = "Stop recording", Style = (Style)o.FindResource("BtnDanger"), Margin = new Thickness(0, 10, 0, 0) };
        btn.Click += (_, _) => stop();
        o._body.Children.Add(btn);
        o.Show();
        return o;
    }
}

/// Splash shown while MacroHub actually loads (settings, macros, window). No artificial delay.
sealed class SplashWindow : Window
{
    readonly TextBlock _status;
    readonly ProgressBar _bar;

    public SplashWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        Title = "MacroHub";
        Width = 420; Height = 260;
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/MacroHub.ico"));
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/MacroHub.png")), Width = 64, Height = 64 };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        _status = new TextBlock { Text = "Starting…", Foreground = (Brush)FindResource("Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        _bar = new ProgressBar { Height = 3, Maximum = 100, Width = 220, Margin = new Thickness(0, 22, 0, 0) };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(logo);
        stack.Children.Add(new TextBlock { Text = "MacroHub", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Txt"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) });
        stack.Children.Add(_bar);
        stack.Children.Add(_status);
        Content = new Border
        {
            Background = (Brush)FindResource("HeroGradient"), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Child = stack,
        };
        Theme.FadeIn((UIElement)Content, 6, 250);
    }

    /// Shows a step and lets the splash repaint before the (real) work runs.
    public async Task Step(string text, double pct)
    {
        _status.Text = text;
        _bar.Value = pct;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
    }
}
