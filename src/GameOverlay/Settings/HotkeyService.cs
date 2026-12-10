using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace GameOverlay.Settings;

/// <summary>
/// Global hotkey (RegisterHotKey) plus the single-instance IPC: a message-only window that a second
/// launch finds by name and pokes to bring up the settings window. Works across elevation levels.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    public static string IpcWindowName => "GameOverlay.Ipc" + Infrastructure.AppPaths.InstanceSuffix;
    public static readonly uint ShowSettingsMessage = RegisterWindowMessage("GameOverlay_ShowSettings");

    private const int HotkeyId = 0x4F41;
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;

    private readonly HwndSource _source;
    private bool _registered;

    public event Action? Pressed;
    public event Action? ShowSettingsRequested;

    public HotkeyService()
    {
        var p = new HwndSourceParameters(IpcWindowName) { ParentWindow = new IntPtr(-3) /* HWND_MESSAGE */, WindowStyle = 0 };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        // Let a non-elevated second instance post to this (possibly elevated) window.
        ChangeWindowMessageFilterEx(_source.Handle, ShowSettingsMessage, 1 /* MSGFLT_ALLOW */, IntPtr.Zero);
    }

    /// <summary>Registers the hotkey. Returns an error message when the combination is taken, null on success.</summary>
    public string? Register(HotkeySettings h)
    {
        Unregister();
        if (!Enum.TryParse<Key>(h.Key, out var key) || key == Key.None) return "Érvénytelen billentyű.";
        var vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (!RegisterHotKey(_source.Handle, HotkeyId, (uint)h.Modifiers | MOD_NOREPEAT, vk))
            return $"A(z) {Describe(h)} kombinációt már egy másik program használja.";
        _registered = true;
        return null;
    }

    public void Unregister()
    {
        if (_registered) UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
    }

    public static string Describe(HotkeySettings h)
    {
        var m = (ModifierKeys)h.Modifiers;
        var parts = new List<string>();
        if (m.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (m.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (m.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (m.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(h.Key);
        return string.Join("+", parts);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            handled = true;
        }
        else if ((uint)msg == ShowSettingsMessage)
        {
            ShowSettingsRequested?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>Called by a second instance: asks the running one to show its settings. True if it was found.</summary>
    public static bool SignalRunningInstance()
    {
        var hwnd = FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, IpcWindowName);
        return hwnd != IntPtr.Zero && PostMessage(hwnd, ShowSettingsMessage, IntPtr.Zero, IntPtr.Zero);
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
}
