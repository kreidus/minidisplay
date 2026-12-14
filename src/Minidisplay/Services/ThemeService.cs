using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Minidisplay.Services;

/// <summary>Applique le thème clair/sombre et la couleur d'accentuation du système.</summary>
public static class ThemeService
{
    public static void Start()
    {
        Apply();
        SystemEvents.UserPreferenceChanged += OnPrefChanged;
    }

    public static void Stop() => SystemEvents.UserPreferenceChanged -= OnPrefChanged;

    private static void OnPrefChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
            Application.Current?.Dispatcher.BeginInvoke(Apply);
    }

    private static bool IsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int v && v == 1;
    }

    private static Color SystemAccent()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int abgr)
                return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
        }
        catch { }
        return Color.FromRgb(0x5B, 0x8C, 0xFF);
    }

    private static void Set(string key, string hex) =>
        Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    public static void Apply()
    {
        if (Application.Current is null) return;
        if (IsLight())
        {
            Set("BgBrush", "#E9EBF0"); Set("CardBrush", "#FFFFFF"); Set("Card2Brush", "#F1F2F6");
            Set("TextBrush", "#14151A"); Set("MutedBrush", "#6A6E7A"); Set("LineBrush", "#D9DBE3");
            Set("TaskbarBrush", "#F3F3F7");
            Set("FlyoutBrush", "#F9F9FB"); Set("HoverBrush", "#E8E9EE");
        }
        else
        {
            Set("BgBrush", "#0B0B0E"); Set("CardBrush", "#17181D"); Set("Card2Brush", "#1F2027");
            Set("TextBrush", "#F2F3F5"); Set("MutedBrush", "#8B8F9A"); Set("LineBrush", "#2A2C35");
            Set("TaskbarBrush", "#202026");
            Set("FlyoutBrush", "#2C2C33"); Set("HoverBrush", "#3B3B44");
        }
        // Accent système, éclairci s'il est trop sombre pour rester lisible sur fond sombre
        var accent = SystemAccent();
        double luma = 0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B;
        if (!IsLight() && luma < 110)
        {
            double k = 0.55;
            accent = Color.FromRgb((byte)(accent.R + (255 - accent.R) * k), (byte)(accent.G + (255 - accent.G) * k), (byte)(accent.B + (255 - accent.B) * k));
        }
        Application.Current.Resources["AccentBrush"] = new SolidColorBrush(accent);
    }
}
