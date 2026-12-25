using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace ClaudeUsageMeter.Services;

/// <summary>
/// 読み取り用の WebView2 が使う CPU の上限。
/// claude.ai のページは開くときに大量のスクリプトを多くのスレッドで一気に処理するので、動いてよい論理プロセッサを 1 つに絞って、
/// パソコン全体の使用率が跳ね上がらないようにする(その分、読み取りは少し長くかかる)。
/// あとから作られるプロセスは、親(ブラウザーのプロセス)の設定を引き継ぐ。
/// </summary>
internal static class CpuLimit
{
    /// <summary>今あるプロセスに上限を付ける(limited = false なら外す)。できなくても読み取りは続ける。</summary>
    public static void Apply(CoreWebView2 core, bool limited)
    {
        try
        {
            if (!GetProcessAffinityMask(GetCurrentProcess(), out _, out nuint system) || system == 0)
            {
                return;
            }
            // 番号のいちばん大きいもの(0 番は Windows の処理が集まりやすいので避ける)。
            nuint mask = limited ? (nuint)1 << BitOperations.Log2(system) : system;
            foreach (var info in core.Environment.GetProcessInfos())
            {
                var process = OpenProcess(0x0200 /* PROCESS_SET_INFORMATION */, false, (uint)info.ProcessId);
                if (process == IntPtr.Zero || !SetProcessAffinityMask(process, mask))
                {
                    Log.Write("Reader", $"CPU の上限を設定できません({info.Kind}): {Marshal.GetLastPInvokeError()}");
                }
                if (process != IntPtr.Zero)
                {
                    CloseHandle(process);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("Reader", $"CPU の上限を設定できません(続行): {ex.GetType().Name}: {ex.Message}");
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint id);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessAffinityMask(IntPtr process, out nuint mask, out nuint system);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessAffinityMask(IntPtr process, nuint mask);
}
