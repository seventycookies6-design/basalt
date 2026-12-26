using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FlowShield.Services;

/// <summary>
/// Registers the per-user Ctrl+Alt+F global hotkey (F4) and forwards presses
/// to a callback. Always removes any previous WndProc hook before adding a new
/// one so toggling the setting never stacks duplicate hooks.
/// </summary>
public sealed class GlobalHotkeyHost : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int WM_HOTKEY = 0x0312;
    private const int GlobalHotkeyId = 0x4653; // arbitrary, app-local id ("FS")
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_F = 0x46;

    private readonly Window _window;
    private readonly Action _onPressed;
    private bool _registered;
    private HwndSource? _source;

    public GlobalHotkeyHost(Window window, Action onPressed)
    {
        _window = window;
        _onPressed = onPressed;
    }

    /// <summary>
    /// Updates registration to match <paramref name="enabled"/>. Returns false
    /// when enabling failed because another app already owns Ctrl+Alt+F.
    /// </summary>
    public bool Configure(bool enabled)
    {
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd == IntPtr.Zero) return true; // not initialised yet; OnSourceInitialized retries

        Unregister(hwnd);
        if (!enabled) return true;

        if (RegisterHotKey(hwnd, GlobalHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_F))
        {
            _registered = true;
            _source = HwndSource.FromHwnd(hwnd);
            _source?.AddHook(WndProc);
            Log.Info("global hotkey registered: Ctrl+Alt+F starts the last sprint");
            return true;
        }

        Log.Warn("global hotkey Ctrl+Alt+F is already in use; leaving it off");
        return false;
    }

    public void Dispose()
    {
        var hwnd = new WindowInteropHelper(_window).Handle;
        Unregister(hwnd);
    }

    private void Unregister(IntPtr hwnd)
    {
        if (_registered && hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(hwnd, GlobalHotkeyId);
            _registered = false;
        }
        if (_source is not null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == GlobalHotkeyId)
        {
            _onPressed();
            handled = true;
        }
        return IntPtr.Zero;
    }
}
