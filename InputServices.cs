using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TDSMacroStudio;

public sealed class InputRecorder : IDisposable
{
    private readonly object _gate = new();
    private readonly NativeMethods.HookProc _keyboardProc;
    private readonly NativeMethods.HookProc _mouseProc;
    private IntPtr _keyboardHook;
    private IntPtr _mouseHook;
    private Stopwatch? _clock;
    private int _lastActionAt;
    private int _lastMouseMoveAt;
    private bool _recording;

    public event Action<MacroAction>? ActionRecorded;
    public event Action? StopHotkeyPressed;
    public event Action? RecordHotkeyPressed;
    public event Action? RunHotkeyPressed;
    public event Action? PanicHotkeyPressed;
    public bool IsRecording => _recording;

    public InputRecorder()
    {
        _keyboardProc = KeyboardCallback;
        _mouseProc = MouseCallback;
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule;
        var handle = NativeMethods.GetModuleHandle(module?.ModuleName);
        _keyboardHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _keyboardProc, handle, 0);
        _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, handle, 0);
        if (_keyboardHook == IntPtr.Zero || _mouseHook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not install global input hooks.");
    }

    public void Start()
    {
        lock (_gate)
        {
            _clock = Stopwatch.StartNew();
            _lastActionAt = 0;
            _lastMouseMoveAt = -100;
            _recording = true;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _recording = false;
            _clock?.Stop();
            _clock = null;
        }
    }

    private IntPtr KeyboardCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
        var data = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
        if ((data.flags & NativeMethods.LLKHF_INJECTED) != 0)
            return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);

        var down = wParam == NativeMethods.WM_KEYDOWN || wParam == NativeMethods.WM_SYSKEYDOWN;
        var up = wParam == NativeMethods.WM_KEYUP || wParam == NativeMethods.WM_SYSKEYUP;
        if (!down && !up) return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);

        if (down)
        {
            switch ((Keys)data.vkCode)
            {
                case Keys.F6: RecordHotkeyPressed?.Invoke(); return new IntPtr(1);
                case Keys.F7: StopHotkeyPressed?.Invoke(); return new IntPtr(1);
                case Keys.F8: RunHotkeyPressed?.Invoke(); return new IntPtr(1);
                case Keys.F9: PanicHotkeyPressed?.Invoke(); return new IntPtr(1);
            }
        }

        if (_recording)
        {
            Add(new MacroAction
            {
                Kind = down ? MacroActionKind.KeyDown : MacroActionKind.KeyUp,
                VirtualKey = (int)data.vkCode
            });
        }
        return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
    }

    private IntPtr MouseCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0 || !_recording)
            return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);

        var data = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
        if ((data.flags & NativeMethods.LLMHF_INJECTED) != 0)
            return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);

        var message = wParam.ToInt32();
        MacroActionKind? kind = message switch
        {
            NativeMethods.WM_MOUSEMOVE => MacroActionKind.MouseMove,
            NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_MBUTTONDOWN => MacroActionKind.MouseDown,
            NativeMethods.WM_LBUTTONUP or NativeMethods.WM_RBUTTONUP or NativeMethods.WM_MBUTTONUP => MacroActionKind.MouseUp,
            NativeMethods.WM_MOUSEWHEEL => MacroActionKind.MouseWheel,
            _ => null
        };
        if (kind is null) return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);

        lock (_gate)
        {
            var elapsed = (int)(_clock?.ElapsedMilliseconds ?? 0);
            if (kind == MacroActionKind.MouseMove && elapsed - _lastMouseMoveAt < 16)
                return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);
            if (kind == MacroActionKind.MouseMove) _lastMouseMoveAt = elapsed;
        }

        var button = message switch
        {
            NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_LBUTTONUP => 1,
            NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_RBUTTONUP => 2,
            NativeMethods.WM_MBUTTONDOWN or NativeMethods.WM_MBUTTONUP => 3,
            _ => 0
        };
        var action = new MacroAction
        {
            Kind = kind.Value,
            ScreenX = data.pt.X,
            ScreenY = data.pt.Y,
            MouseButton = button,
            WheelDelta = kind == MacroActionKind.MouseWheel ? unchecked((short)(data.mouseData >> 16)) : 0
        };
        if (NativeMethods.TryGetRobloxClient(out _, out var client) && client.Width > 0 && client.Height > 0)
        {
            action.X = Math.Clamp((data.pt.X - client.Left) / (double)client.Width, 0, 1);
            action.Y = Math.Clamp((data.pt.Y - client.Top) / (double)client.Height, 0, 1);
        }
        Add(action);
        return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    private void Add(MacroAction action)
    {
        lock (_gate)
        {
            if (!_recording || _clock is null) return;
            var elapsed = (int)_clock.ElapsedMilliseconds;
            action.DelayMs = Math.Max(0, elapsed - _lastActionAt);
            _lastActionAt = elapsed;
        }
        ActionRecorded?.Invoke(action);
    }

    public void Dispose()
    {
        Stop();
        if (_keyboardHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(_keyboardHook);
        if (_mouseHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(_mouseHook);
        _keyboardHook = _mouseHook = IntPtr.Zero;
    }
}

public static class InputPlayer
{
    public static void Perform(MacroAction action)
    {
        switch (action.Kind)
        {
            case MacroActionKind.MouseMove:
                Move(GetMousePoint(action));
                break;
            case MacroActionKind.MouseDown:
                MouseButton(action.MouseButton, true);
                break;
            case MacroActionKind.MouseUp:
                MouseButton(action.MouseButton, false);
                break;
            case MacroActionKind.MouseWheel:
                SendMouse(0, 0, NativeMethods.MOUSEEVENTF_WHEEL, unchecked((uint)action.WheelDelta));
                break;
            case MacroActionKind.KeyDown:
                Key(action.VirtualKey, true);
                break;
            case MacroActionKind.KeyUp:
                Key(action.VirtualKey, false);
                break;
        }
    }

    public static Point GetMousePoint(MacroAction action)
    {
        if (NativeMethods.TryGetRobloxClient(out _, out var client))
            return new Point(client.Left + (int)Math.Round(action.X * client.Width),
                client.Top + (int)Math.Round(action.Y * client.Height));
        return new Point(action.ScreenX, action.ScreenY);
    }

    public static void Move(Point point)
    {
        var screen = NativeMethods.GetVirtualScreen();
        var x = (int)Math.Round((point.X - screen.Left) * 65535d / Math.Max(1, screen.Width - 1));
        var y = (int)Math.Round((point.Y - screen.Top) * 65535d / Math.Max(1, screen.Height - 1));
        SendMouse(x, y, NativeMethods.MOUSEEVENTF_MOVE | NativeMethods.MOUSEEVENTF_ABSOLUTE |
            NativeMethods.MOUSEEVENTF_VIRTUALDESK, 0);
    }

    public static void Click(Point point, int button = 1)
    {
        Move(point);
        MouseButton(button, true);
        Thread.Sleep(45);
        MouseButton(button, false);
    }

    public static void Key(int virtualKey, bool down)
    {
        var input = new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            U = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = (ushort)virtualKey,
                    dwFlags = down ? 0 : NativeMethods.KEYEVENTF_KEYUP
                }
            }
        };
        Send([input]);
    }

    public static void ReleaseSafetyKeys()
    {
        foreach (var key in new[] { Keys.W, Keys.A, Keys.S, Keys.D, Keys.Space, Keys.ShiftKey, Keys.ControlKey,
                     Keys.LButton, Keys.RButton })
        {
            if (key == Keys.LButton) MouseButton(1, false);
            else if (key == Keys.RButton) MouseButton(2, false);
            else Key((int)key, false);
        }
    }

    private static void MouseButton(int button, bool down)
    {
        var flags = (button, down) switch
        {
            (1, true) => NativeMethods.MOUSEEVENTF_LEFTDOWN,
            (1, false) => NativeMethods.MOUSEEVENTF_LEFTUP,
            (2, true) => NativeMethods.MOUSEEVENTF_RIGHTDOWN,
            (2, false) => NativeMethods.MOUSEEVENTF_RIGHTUP,
            (3, true) => NativeMethods.MOUSEEVENTF_MIDDLEDOWN,
            (3, false) => NativeMethods.MOUSEEVENTF_MIDDLEUP,
            _ => 0u
        };
        if (flags != 0) SendMouse(0, 0, flags, 0);
    }

    private static void SendMouse(int x, int y, uint flags, uint data)
    {
        var input = new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_MOUSE,
            U = new NativeMethods.InputUnion
            {
                mi = new NativeMethods.MOUSEINPUT { dx = x, dy = y, dwFlags = flags, mouseData = data }
            }
        };
        Send([input]);
    }

    private static void Send(NativeMethods.INPUT[] inputs)
    {
        if (NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>()) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SendInput failed.");
    }
}
