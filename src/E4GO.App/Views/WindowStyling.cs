using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace E4GO.Views;

/// <summary>Window behaviour shared by the main window and the dialogs.</summary>
internal static class WindowStyling
{
    /// <summary>Space kept free around a window so its title bar and edges never touch the screen edge or the taskbar.</summary>
    public const double ScreenMargin = 24;

    // DWMWA_USE_IMMERSIVE_DARK_MODE: 20 on current Windows 10 and Windows 11, 19 on the first Windows 10 builds that had it.
    private const int DarkModeAttribute = 20;
    private const int DarkModeAttributeOld = 19;

    // System32 only: a portable EXE often sits in Downloads, where a look-alike DLL could have been planted.
    [DllImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>
    /// Shrinks a window that is bigger than the usable screen and centers it in the work area (the screen minus the
    /// taskbar). WPF sizes are device-independent: at 125% display scaling a 1180-wide window needs 1475 real pixels,
    /// so on a 1366-pixel screen its right side, with the minimize, maximize and close buttons, ended up off-screen.
    /// Call once from the constructor, after InitializeComponent.
    /// </summary>
    public static void FitToWorkArea(Window window)
    {
        Rect work = SystemParameters.WorkArea;
        double maxWidth = work.Width - ScreenMargin;
        double maxHeight = work.Height - ScreenMargin;

        window.Width = Math.Min(window.Width, maxWidth);
        window.Height = Math.Min(window.Height, maxHeight);
        window.MinWidth = Math.Min(window.MinWidth, maxWidth);
        window.MinHeight = Math.Min(window.MinHeight, maxHeight);

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = work.Left + (work.Width - window.Width) / 2;
        window.Top = work.Top + (work.Height - window.Height) / 2;
    }

    /// <summary>
    /// Gives the title bar, including its minimize, maximize and close buttons, the light or dark look of the app.
    /// Call from OnSourceInitialized; ThemeManager calls it again for every open window when Windows changes mode.
    /// Cosmetic only: where Windows does not support it, the normal title bar stays.
    /// </summary>
    public static void ApplyTitleBarTheme(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return; // Not shown yet: OnSourceInitialized applies it.

        int on = ThemeManager.IsDark ? 1 : 0;
        try
        {
            if (DwmSetWindowAttribute(handle, DarkModeAttribute, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, DarkModeAttributeOld, ref on, sizeof(int));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Nothing to do: the window simply keeps the standard title bar.
        }
    }
}
