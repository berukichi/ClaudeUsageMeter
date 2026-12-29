using System.Runtime.InteropServices;

namespace ClaudeUsageMeter.Services;

/// <summary>画面を見られる状態か(画面が消えておらず、ロックもされていないか)を見張る。UI スレッドで使う。</summary>
internal sealed class ScreenState : IDisposable
{
    private const uint WM_POWERBROADCAST = 0x0218, WM_WTSSESSION_CHANGE = 0x02B1;
    private const int PBT_POWERSETTINGCHANGE = 0x8013, WTS_SESSION_LOCK = 7, WTS_SESSION_UNLOCK = 8;
    private static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    private readonly MessageWindow _window;
    private readonly IntPtr _power;
    private readonly bool _session;
    private bool _displayOn = true;
    private bool _locked;

    public bool Visible { get; private set; } = true;

    /// <summary><see cref="Visible"/> が変わった。</summary>
    public event Action? Changed;

    public ScreenState(MessageWindow window)
    {
        _window = window;
        _window.Received += OnMessage;
        var setting = GUID_CONSOLE_DISPLAY_STATE;
        _power = RegisterPowerSettingNotification(window.Handle, ref setting, 0 /* DEVICE_NOTIFY_WINDOW_HANDLE */);
        _session = WTSRegisterSessionNotification(window.Handle, 0 /* NOTIFY_FOR_THIS_SESSION */);
        if (_power == IntPtr.Zero || !_session)
        {
            Log.Write("Screen", $"画面の状態の知らせを一部受け取れません(画面: {_power != IntPtr.Zero}、ロック: {_session})");
        }
    }

    private void OnMessage(uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_POWERBROADCAST && (int)wParam == PBT_POWERSETTINGCHANGE && lParam != IntPtr.Zero)
        {
            // POWERBROADCAST_SETTING: GUID(16 バイト)、長さ(4 バイト)、値。値は 0=消えている、1=ついている、2=暗くなっている。
            if (Marshal.PtrToStructure<Guid>(lParam) == GUID_CONSOLE_DISPLAY_STATE)
            {
                _displayOn = Marshal.ReadInt32(lParam, 20) != 0;
            }
        }
        else if (msg == WM_WTSSESSION_CHANGE && (int)wParam is WTS_SESSION_LOCK or WTS_SESSION_UNLOCK)
        {
            _locked = (int)wParam == WTS_SESSION_LOCK;
        }
        else
        {
            return;
        }
        bool visible = _displayOn && !_locked;
        if (visible != Visible)
        {
            Visible = visible;
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        _window.Received -= OnMessage;
        if (_power != IntPtr.Zero)
        {
            UnregisterPowerSettingNotification(_power);
        }
        if (_session)
        {
            WTSUnRegisterSessionNotification(_window.Handle);
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    [DllImport("wtsapi32.dll")]
    private static extern bool WTSRegisterSessionNotification(IntPtr hwnd, uint flags);

    [DllImport("wtsapi32.dll")]
    private static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);
}
