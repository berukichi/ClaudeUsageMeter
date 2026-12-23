using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace ClaudeUsageMeter;

/// <summary>
/// エントリポイント。通知領域に常駐するので二重起動を防ぐ。2つ目は、動いているほうへ「設定画面を開いて」と知らせて終わる。
/// (パッケージなしで動かすので、Kotoha の AppInstance ではなく、名前付きのミューテックスで見分ける。)
/// </summary>
public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, @"Local\ClaudeUsageMeter.Main", out bool first);
        if (!first)
        {
            var running = Win32.FindWindowEx(IntPtr.Zero, IntPtr.Zero, MessageWindow.ClassName, null);
            if (running != IntPtr.Zero)
            {
                // 前面に出る権限はこちら(ユーザーが起動した側)にあるので、知らせる前に許可しておく。
                Win32.GetWindowThreadProcessId(running, out uint pid);
                Win32.AllowSetForegroundWindow((int)pid);
                Win32.PostMessageW(running, App.ShowSettingsMessage, IntPtr.Zero, IntPtr.Zero);
            }
            return 0;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        GC.KeepAlive(mutex);
        return 0;
    }
}
