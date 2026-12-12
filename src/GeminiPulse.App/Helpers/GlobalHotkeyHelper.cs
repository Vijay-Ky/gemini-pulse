using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GeminiPulse.App.Helpers;

public sealed class GlobalHotkeyHelper : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint VkG = 0x47;
    private const int HotkeyId = 9001;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _source;
    private IntPtr _hwnd;
    private Action? _callback;

    public void Register(Window window, Action onPressed)
    {
        _callback = onPressed;
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(HwndHook);
        RegisterHotKey(_hwnd, HotkeyId, ModControl | ModShift, VkG);
    }

    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            _callback?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, HotkeyId);
            _hwnd = IntPtr.Zero;
        }
        _source?.RemoveHook(HwndHook);
    }
}
