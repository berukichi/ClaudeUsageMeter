namespace ClaudeUsageMeter;

/// <summary>診断ログ(%LocalAppData%\ClaudeUsageMeter\logs\app.log)。書き込みに失敗しても何もしない。</summary>
internal static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();
    private static string? _path;

    public static string PathOrNull()
    {
        if (_path == null)
        {
            string dir = System.IO.Path.Combine(AppInfo.DataDirectory, "logs");
            Directory.CreateDirectory(dir);
            _path = System.IO.Path.Combine(dir, "app.log");
        }
        return _path;
    }

    public static void Write(string category, string message)
    {
        try
        {
            lock (Gate)
            {
                string path = PathOrNull();
                // 大きくなりすぎたら1世代だけ残して作り直す。
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                {
                    File.Move(path, path + ".1", overwrite: true);
                }
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{category}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // ログの失敗で動作を止めない。
        }
    }
}
