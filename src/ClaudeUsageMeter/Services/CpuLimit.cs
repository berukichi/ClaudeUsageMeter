using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace ClaudeUsageMeter.Services;

/// <summary>
/// 読み取り用の WebView2 が使う CPU の上限。
/// claude.ai のページは読み込むときに多くのスレッドで一気に CPU を使うので、動いてよい論理プロセッサの数を絞って、
/// パソコン全体の使用率が跳ね上がらないようにする(その分、読み取りは少し長くかかる)。
/// あとから作られるプロセスは、親(ブラウザーのプロセス)の設定を引き継ぐ。
/// </summary>
internal static class CpuLimit
{
    private static int Count => UsageReader.Try("cpu1") ? 1 : UsageReader.Try("cpu2") ? 2 : 0;

    public static void Apply(CoreWebView2 core, bool limited)
    {
        if (Count == 0)
        {
            return;
        }
        try
        {
            if (!GetProcessAffinityMask(GetCurrentProcess(), out _, out nuint system) || system == 0)
            {
                return;
            }
            nuint mask = limited ? Pick(system, Count) : system;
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

    /// <summary>available のうち、番号の大きいほうから count 個。1 つおきに選ぶ(隣どうしは同じコアのことが多いため)。</summary>
    private static nuint Pick(nuint available, int count)
    {
        nuint mask = 0;
        var rest = available;
        for (int i = 0; i < count && rest != 0; i++)
        {
            int top = BitOperations.Log2(rest);
            mask |= (nuint)1 << top;
            rest &= ~((nuint)1 << top);
            if (top > 0 && (rest & ~((nuint)1 << (top - 1))) != 0)
            {
                rest &= ~((nuint)1 << (top - 1));
            }
        }
        return mask;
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
