using System.Text.Json;
using System.Text.Json.Serialization;
using ClaudeUsageMeter.Core;

namespace ClaudeUsageMeter.Services;

/// <summary>
/// タスクバーのどこに出すか。QuickSlot・TrayAudioMixer・Kotoha と同じ値と意味(docs/taskbar-order.md)。値は変えないこと。
/// FarLeft: 左端。Left: 標準のアイコンの左隣。Right: 標準のアイコンの右隣。FarRight: 右端(通知領域の隣)。Center: 真ん中。
/// </summary>
public enum TaskbarSide { Left, Right, FarLeft, FarRight, Center }

public sealed class TaskbarConfig
{
    public bool Enabled { get; set; } = true;
    public TaskbarSide Side { get; set; } = TaskbarSide.Right;

    /// <summary>すべてのモニターのタスクバーに出すか(既定はメインのタスクバーだけ)。</summary>
    public bool AllMonitors { get; set; }
}

public sealed class AppSettings
{
    public TaskbarConfig Taskbar { get; set; } = new();

    /// <summary>タスクバーに出す項目(この順に並べる)。ホバーではいつもすべてを出す。</summary>
    public List<UsageItem> Items { get; set; } = new() { UsageItem.Session, UsageItem.Weekly };

    /// <summary>読み直す間隔(分)。</summary>
    public int RefreshMinutes { get; set; } = 5;

    public bool Welcomed { get; set; }

    public static readonly int[] RefreshChoices = { 1, 2, 5, 10, 15, 30 };
}

/// <summary>設定の読み書き。%LocalAppData%\ClaudeUsageMeter\settings.json。</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly string _path = Path.Combine(AppInfo.DataDirectory, "settings.json");

    public AppSettings Current { get; private set; } = new();

    public event Action? Changed;

    public SettingsStore()
    {
        try
        {
            if (File.Exists(_path))
            {
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Options) ?? new AppSettings();
            }
        }
        catch (Exception ex)
        {
            Log.Write("Settings", $"設定の読み込みに失敗(既定値で起動): {ex.Message}");
            try
            {
                File.Copy(_path, _path + ".broken", overwrite: true);
            }
            catch (Exception)
            {
                // 残せなくても続ける。
            }
        }
        Normalize(Current);
    }

    private static void Normalize(AppSettings s)
    {
        s.Taskbar ??= new();
        if (!Enum.IsDefined(s.Taskbar.Side))
        {
            s.Taskbar.Side = TaskbarSide.Right;
        }
        s.Items = (s.Items ?? new()).Where(i => Enum.IsDefined(i)).Distinct().ToList();
        if (!AppSettings.RefreshChoices.Contains(s.RefreshMinutes))
        {
            s.RefreshMinutes = 5;
        }
    }

    /// <summary>変更して保存し、表示へ反映する。UI スレッドから呼ぶ。</summary>
    public void Update(Action<AppSettings> change)
    {
        change(Current);
        Normalize(Current);
        try
        {
            string temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Current, Options));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Write("Settings", $"設定の保存に失敗: {ex.Message}");
        }
        Changed?.Invoke();
    }
}
