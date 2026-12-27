using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace E4GO.Views;

/// <summary>
/// Keeps the app's colours and logo in step with the Windows "default app mode" setting (Settings, Personalization,
/// Colors), both at start-up and while the app is open. The brushes in the app resources are changed in place, so
/// every element that uses them follows the switch, whether it asked for them with DynamicResource in XAML or with
/// FindResource in code (most of the pages are built in code).
/// </summary>
internal static class ThemeManager
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>Light colours by brush name. The dark colours are the ones App.xaml defines.</summary>
    private static readonly Dictionary<string, string> LightPalette = new()
    {
        ["BackgroundBrush"] = "#F3F5F5",
        ["PanelBrush"] = "#FFFFFF",
        ["AccentBrush"] = "#CDEBE9",
        ["HighlightBrush"] = "#0D7377",
        ["TextBrush"] = "#1B1F1F",
        ["MutedBrush"] = "#5A6666",
        ["BorderBrush"] = "#D3D9D9",
        ["ConsoleBrush"] = "#F7F9F9",
        ["SidebarBrush"] = "#ECF0F0",
        ["BarBrush"] = "#FAFBFB",
        ["ChipBrush"] = "#E7ECEC",
        ["ChipAccentBrush"] = "#D6EFED"
    };

    private static Dictionary<string, Color>? _darkPalette;
    private static bool? _isLight;

    /// <summary>True until the light theme is applied, so the app keeps its original look if the Windows setting is unreadable.</summary>
    public static bool IsDark => _isLight != true;

    /// <summary>Applies the current Windows mode and follows it from now on. Call from App.OnStartup, before any window exists.</summary>
    public static void Start()
    {
        Apply(SystemUsesLightApps());
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public static void Stop() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;

    private static void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // Raised on a background thread for every kind of Windows setting change, so re-read the mode on the UI
        // thread and let Apply ignore it when the mode did not change.
        Application.Current?.Dispatcher.InvokeAsync(() => Apply(SystemUsesLightApps()));
    }

    private static void Apply(bool light)
    {
        if (_isLight == light)
            return;

        ResourceDictionary resources = Application.Current.Resources;
        _darkPalette ??= LightPalette.Keys.ToDictionary(key => key, key => ((SolidColorBrush)resources[key]).Color);
        _isLight = light;

        foreach (string key in LightPalette.Keys)
            SetBrush(resources, key, light ? (Color)ColorConverter.ConvertFromString(LightPalette[key])! : _darkPalette[key]);

        ApplyControlTheme(resources, light);

        try
        {
            resources["LogoSource"] = new BitmapImage(
                new Uri($"pack://application:,,,/Assets/e4go-logo-{(light ? "light" : "dark")}-mode.png", UriKind.Absolute));
        }
        catch (IOException)
        {
            // Cosmetic only: if the logo was not bundled into the build, the app still opens, just without it.
        }

        foreach (Window window in Application.Current.Windows)
            WindowStyling.ApplyTitleBarTheme(window);
    }

    /// <summary>
    /// Keeps WPF UI's controls in step with the app's own brushes. The theme dictionary is switched directly, not through
    /// ApplicationThemeManager.Apply, which also restyles the main window and would strip the icon and system menu from
    /// its native title bar.
    /// </summary>
    private static void ApplyControlTheme(ResourceDictionary resources, bool light)
    {
        foreach (ThemesDictionary theme in resources.MergedDictionaries.OfType<ThemesDictionary>())
            theme.Theme = light ? ApplicationTheme.Light : ApplicationTheme.Dark;

        // The brand teal, not the Windows accent colour, in both themes.
        var accent = (Color)resources["AccentColor"];
        ApplicationAccentColorManager.Apply(accent, accent, accent, accent);
    }

    private static void SetBrush(ResourceDictionary resources, string key, Color color)
    {
        // Swapping in a new brush would only reach DynamicResource users: pages built in code hold the old instance
        // from FindResource and would stay in the previous colours (dark cards under dark text after a switch).
        if (resources[key] is SolidColorBrush { IsFrozen: false } brush)
            brush.Color = color;
        else
            resources[key] = new SolidColorBrush(color);
    }

    /// <summary>Reads Windows' "Choose your default app mode". Missing or unreadable counts as dark.</summary>
    private static bool SystemUsesLightApps()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}