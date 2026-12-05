using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu;

/// <summary>
/// Reads wheel messages from the current UI thread during the OLE drag loop,
/// which can consume mouse messages before WPF raises PreviewMouseWheel.
/// </summary>
internal sealed class LibraryDragWheel : IDisposable
{
    private const int WhGetMessage = 3;
    private const int WmMouseWheel = 0x020A;
    private const int WmNull = 0;
    private const int PmRemove = 1;

    private readonly Func<int, bool> _onWheel;
    private readonly HookProc _callback;
    private IntPtr _hook;

    public LibraryDragWheel(Func<int, bool> onWheel)
    {
        _onWheel = onWheel;
        _callback = OnMessage;
        _hook = SetWindowsHookEx(WhGetMessage, _callback, IntPtr.Zero, GetCurrentThreadId());
    }

    private IntPtr OnMessage(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && wParam.ToInt64() == PmRemove && lParam != IntPtr.Zero)
        {
            var message = Marshal.PtrToStructure<MSG>(lParam);
            if (message.message == WmMouseWheel)
            {
                int delta = unchecked((short)(message.wParam.ToInt64() >> 16));
                if (_onWheel(delta))
                {
                    // The queued delta owns this message. Prevent a second
                    // scroll if the OLE loop also dispatches it to WPF.
                    Marshal.WriteInt32(lParam, IntPtr.Size, WmNull);
                }
            }
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero)
            return;

        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc callback, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
