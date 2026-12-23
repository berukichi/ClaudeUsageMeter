using Microsoft.Win32;

namespace ClaudeUsageMeter.Services;

/// <summary>
/// Windows の起動時に自動で起動するか。パッケージなしのアプリなので、ユーザーごとの「Run」レジストリに exe の場所を書く。
/// (Windows の「設定 → アプリ → スタートアップ」にも出て、そこでもオフにできる。)
/// </summary>
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppInfo.Id) is string value && value.Length > 0;
        }
    }

    public static void Set(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on)
            {
                key.SetValue(AppInfo.Id, Command);
            }
            else
            {
                key.DeleteValue(AppInfo.Id, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            Log.Write("Startup", $"自動起動の設定を変えられません: {ex.Message}");
        }
    }

    /// <summary>フォルダーを移したあとも動くよう、オンなら今の exe の場所に書き直す。</summary>
    public static void Refresh()
    {
        if (IsEnabled)
        {
            Set(true);
        }
    }
}
