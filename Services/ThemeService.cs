using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BetterScan.Services;

public enum AppTheme
{
    Dark,
    Light
}

public interface IThemeService
{
    AppTheme CurrentTheme { get; }
    void ApplyTheme(AppTheme theme);
    void ApplyWindowTheme(Window window);
    AppTheme ToggleTheme();
}

public sealed class ThemeService : IThemeService
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaCaptionColor = 35;

    // Win32 COLORREF is 0x00BBGGRR
    private const int DarkCaptionColor = 0x00201B18;  // #181B20
    private const int LightCaptionColor = 0x00F8F4F2; // #F2F4F8

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public AppTheme CurrentTheme { get; private set; } = AppTheme.Dark;

    public void ApplyTheme(AppTheme theme)
    {
        var app = Application.Current;
        if (app is null) return;

        var uri = theme == AppTheme.Dark
            ? new Uri("pack://application:,,,/Themes/DarkTheme.xaml", UriKind.Absolute)
            : new Uri("pack://application:,,,/Themes/LightTheme.xaml", UriKind.Absolute);

        var dictionaries = app.Resources.MergedDictionaries;
        var existingTheme = dictionaries.FirstOrDefault(d =>
            d.Source is not null &&
            (d.Source.OriginalString.Contains("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
             d.Source.OriginalString.Contains("LightTheme.xaml", StringComparison.OrdinalIgnoreCase)));

        var newDict = new ResourceDictionary { Source = uri };
        if (existingTheme is not null)
        {
            var idx = dictionaries.IndexOf(existingTheme);
            dictionaries[idx] = newDict;
        }
        else
        {
            dictionaries.Insert(0, newDict);
        }

        CurrentTheme = theme;

        foreach (Window window in app.Windows)
        {
            ApplyWindowTheme(window);
        }
    }

    public void ApplyWindowTheme(Window window)
    {
        if (window is null) return;

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            EventHandler? handler = null;
            handler = (_, _) =>
            {
                window.SourceInitialized -= handler;
                ApplyTitleBarTheme(new WindowInteropHelper(window).Handle, CurrentTheme);
            };
            window.SourceInitialized += handler;
            return;
        }

        ApplyTitleBarTheme(hwnd, CurrentTheme);
    }

    public AppTheme ToggleTheme()
    {
        var next = CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        ApplyTheme(next);
        return next;
    }

    private static void ApplyTitleBarTheme(IntPtr hwnd, AppTheme theme)
    {
        if (hwnd == IntPtr.Zero) return;

        try
        {
            var useDarkMode = theme == AppTheme.Dark ? 1 : 0;
            var result = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDarkMode, sizeof(int));
            if (result != 0)
            {
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref useDarkMode, sizeof(int));
            }

            var captionColor = theme == AppTheme.Dark ? DarkCaptionColor : LightCaptionColor;
            DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));
        }
        catch
        {
            // Silently ignore on older Windows builds that do not support these DWM attributes.
        }
    }
}
