using System.Globalization;
using System.Reflection;

namespace ClaudeUsageMeter;

/// <summary>アプリの名前など。</summary>
internal static class AppInfo
{
    public const string Name = "Claude Usage Meter";

    /// <summary>ファイルやレジストリに使う、空白のない名前。</summary>
    public const string Id = "ClaudeUsageMeter";

    public static string Version =>
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>設定・ログ・ログイン情報(WebView2 のプロファイル)を置くところ。%LocalAppData%\ClaudeUsageMeter。</summary>
    public static string DataDirectory
    {
        get
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Id);
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}

/// <summary>表示の文言。Windows の表示言語が日本語なら日本語、それ以外は英語にする(Kotoha と同じ)。</summary>
internal static class Loc
{
    private static readonly bool Japanese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";

    public static string T(string ja, string en) => Japanese ? ja : en;
}
