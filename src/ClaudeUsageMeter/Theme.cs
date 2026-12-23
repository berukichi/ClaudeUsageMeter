using Windows.UI;
using Windows.UI.ViewManagement;

namespace ClaudeUsageMeter;

/// <summary>Windows のテーマに関すること。モジュールの配色は <see cref="Dock.DockThemeService"/>。</summary>
internal static class Theme
{
    private static readonly UISettings Settings = new();

    public static Color Accent(bool onLight) => Settings.GetColorValue(onLight ? UIColorType.AccentDark1 : UIColorType.AccentLight2);

    public static Color? TryParse(string? hex)
    {
        var s = hex?.Trim().TrimStart('#');
        return s?.Length == 6 && uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out uint v)
            ? Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : null;
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>タスクバーが明るい配色か。</summary>
    public static bool IsTaskbarLight()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is 1;
    }
}
