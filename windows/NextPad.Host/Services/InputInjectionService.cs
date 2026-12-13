using System.Runtime.InteropServices;
using NextPad.Core.Input;
using NextPad.Core.Models;
using NextPad.Core.Protocol;

namespace NextPad.Host.Services;

public sealed class InputInjectionService : IDisposable
{
    private const uint INPUT_MOUSE = 0;
    private const uint INPUT_KEYBOARD = 1;

    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint MOUSEEVENTF_HWHEEL = 0x01000;
    private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;

    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    // Windows Ink Synthetic Pointer constants
    private const uint PT_PEN = 3;
    private const uint POINTER_FEEDBACK_DEFAULT = 1;
    private const uint POINTER_FLAG_NONE = 0x00000000;
    private const uint POINTER_FLAG_INRANGE = 0x00000002;
    private const uint POINTER_FLAG_INCONTACT = 0x00000004;
    private const uint POINTER_FLAG_PRIMARY = 0x00002000;
    private const uint POINTER_FLAG_DOWN = 0x00010000;
    private const uint POINTER_FLAG_UPDATE = 0x00020000;
    private const uint POINTER_FLAG_UP = 0x00040000;
    private const uint POINTER_FLAG_CANCELED = 0x00008000;

    private const uint PEN_MASK_PRESSURE = 0x00000001;
    private const uint PEN_MASK_ROTATION = 0x00000002;
    private const uint PEN_MASK_TILT_X = 0x00000004;
    private const uint PEN_MASK_TILT_Y = 0x00000008;
    private const uint PEN_FLAG_BARREL = 0x00000001;
    private const uint PEN_FLAG_INVERTED = 0x00000002;
    private const uint PEN_FLAG_ERASER = 0x00000004;

    private readonly VirtualDisplayService _displayService;
    private IntPtr _syntheticPenHandle = IntPtr.Zero;
    private bool _syntheticPenAttempted;
    private bool _stylusActiveFallback;
    private float _lastSmoothX = -1f;
    private float _lastSmoothY = -1f;

    public bool IsWindowsInkPenActive => _syntheticPenHandle != IntPtr.Zero;

    public InputInjectionService(VirtualDisplayService displayService)
    {
        _displayService = displayService;
    }

    public void InjectPointer(PointerEventPacket evt, AppSettings settings)
    {
        switch (evt.Action)
        {
            case PointerAction.RelativeMove:
            {
                var dx = (int)Math.Round(evt.DeltaX * settings.PointerSensitivity);
                var dy = (int)Math.Round(evt.DeltaY * settings.PointerSensitivity);
                SendMouseInput(dx, dy, 0, MOUSEEVENTF_MOVE);
                break;
            }
            case PointerAction.AbsoluteMove:
            {
                MoveAbsoluteOnMonitor(evt.NormX, evt.NormY, settings);
                break;
            }
            case PointerAction.ButtonDown:
            {
                if (evt.NormX >= 0f && evt.NormY >= 0f && (evt.NormX > 0f || evt.NormY > 0f))
                    MoveAbsoluteOnMonitor(evt.NormX, evt.NormY, settings);
                SendMouseInput(0, 0, 0, ButtonToDownFlag(evt.Button));
                break;
            }
            case PointerAction.ButtonUp:
            {
                SendMouseInput(0, 0, 0, ButtonToUpFlag(evt.Button));
                break;
            }
            case PointerAction.VerticalScroll:
            {
                var wheel = (int)Math.Round(evt.ScrollDelta * 120f * settings.ScrollSensitivity);
                SendMouseInput(0, 0, unchecked((uint)wheel), MOUSEEVENTF_WHEEL);
                break;
            }
            case PointerAction.HorizontalScroll:
            {
                var wheel = (int)Math.Round(evt.ScrollDelta * 120f * settings.ScrollSensitivity);
                SendMouseInput(0, 0, unchecked((uint)wheel), MOUSEEVENTF_HWHEEL);
                break;
            }
            case PointerAction.PinchZoom:
            {
                if (!settings.EnableGestures) return;
                // Ctrl + Mouse Wheel for native Windows zoom
                SendVirtualKey(0x11, false); // VK_CONTROL down
                var wheel = (int)Math.Round(evt.ScrollDelta * 120f);
                SendMouseInput(0, 0, unchecked((uint)wheel), MOUSEEVENTF_WHEEL);
                SendVirtualKey(0x11, true); // VK_CONTROL up
                break;
            }
        }
    }

    public void InjectStylus(StylusEventPacket evt, AppSettings settings)
    {
        var normX = evt.NormX;
        var normY = evt.NormY;

        if (evt.Action is StylusAction.Down or StylusAction.Hover)
        {
            _lastSmoothX = normX;
            _lastSmoothY = normY;
        }
        else if (evt.Action == StylusAction.Move && _lastSmoothX >= 0f && settings.InputSmoothing > 0.01f)
        {
            (_lastSmoothX, _lastSmoothY) = CoordinateMapper.ApplyExponentialSmoothing(
                _lastSmoothX, _lastSmoothY, normX, normY, settings.InputSmoothing);
            normX = _lastSmoothX;
            normY = _lastSmoothY;
        }

        var bounds = GetActiveMonitorBounds(settings.SelectedMonitorIndex);
        var (px, py) = CoordinateMapper.MapNormalizedToMonitor(normX, normY, bounds, settings.Calibration);
        var pressure = CoordinateMapper.ApplyPressureCurve(evt.Pressure, settings.PressureCurve);

        EnsureSyntheticPenDevice();
        if (_syntheticPenHandle != IntPtr.Zero && TryInjectWindowsInkPen(evt, px, py, pressure))
        {
            return;
        }

        // Graceful fallback to high-precision absolute mouse pointer when OS blocks synthetic pen
        MoveAbsolutePixels(px, py);
        switch (evt.Action)
        {
            case StylusAction.Down:
                _stylusActiveFallback = true;
                SendMouseInput(0, 0, 0, MOUSEEVENTF_LEFTDOWN);
                break;
            case StylusAction.Up:
            case StylusAction.Cancel:
                if (_stylusActiveFallback)
                {
                    _stylusActiveFallback = false;
                    SendMouseInput(0, 0, 0, MOUSEEVENTF_LEFTUP);
                }
                break;
        }
    }

    public void InjectKeyEvent(KeyEventMessage msg)
    {
        switch (msg.Action.ToLowerInvariant())
        {
            case "text":
                if (!string.IsNullOrEmpty(msg.Text))
                    SendUnicodeText(msg.Text);
                break;
            case "down":
                if (msg.VirtualKey is > 0 and < 256)
                    SendVirtualKey((ushort)msg.VirtualKey, false);
                break;
            case "up":
                if (msg.VirtualKey is > 0 and < 256)
                    SendVirtualKey((ushort)msg.VirtualKey, true);
                break;
            case "press":
                PressWithModifiers(msg.Modifiers, (ushort)msg.VirtualKey);
                break;
            case "shortcut":
                if (!string.IsNullOrWhiteSpace(msg.Text))
                    ExecuteShortcutString(msg.Text);
                break;
        }
    }

    public void ExecuteShortcutString(string shortcut)
    {
        if (string.IsNullOrWhiteSpace(shortcut)) return;
        var parts = shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return;

        var modifiers = new List<ushort>();
        ushort mainKey = 0;

        foreach (var part in parts)
        {
            var upper = part.ToUpperInvariant();
            switch (upper)
            {
                case "CTRL":
                case "CONTROL":
                    modifiers.Add(0x11);
                    break;
                case "SHIFT":
                    modifiers.Add(0x10);
                    break;
                case "ALT":
                    modifiers.Add(0x12);
                    break;
                case "WIN":
                case "META":
                    modifiers.Add(0x5B);
                    break;
                default:
                    mainKey = MapKeyNameToVirtualKey(upper);
                    break;
            }
        }

        foreach (var mod in modifiers) SendVirtualKey(mod, false);
        if (mainKey != 0)
        {
            SendVirtualKey(mainKey, false);
            SendVirtualKey(mainKey, true);
        }
        for (var i = modifiers.Count - 1; i >= 0; i--)
            SendVirtualKey(modifiers[i], true);
    }

    private void PressWithModifiers(string[]? modifiers, ushort vk)
    {
        var modVks = new List<ushort>();
        if (modifiers is not null)
        {
            foreach (var m in modifiers)
            {
                var mv = m.ToUpperInvariant() switch
                {
                    "CTRL" or "CONTROL" => (ushort)0x11,
                    "SHIFT" => (ushort)0x10,
                    "ALT" => (ushort)0x12,
                    "WIN" or "META" => (ushort)0x5B,
                    _ => (ushort)0
                };
                if (mv != 0) modVks.Add(mv);
            }
        }

        foreach (var m in modVks) SendVirtualKey(m, false);
        if (vk is > 0 and < 256)
        {
            SendVirtualKey(vk, false);
            SendVirtualKey(vk, true);
        }
        for (var i = modVks.Count - 1; i >= 0; i--) SendVirtualKey(modVks[i], true);
    }

    private static ushort MapKeyNameToVirtualKey(string key)
    {
        if (key.Length == 1)
        {
            var c = key[0];
            if (c is >= 'A' and <= 'Z') return c;
            if (c is >= '0' and <= '9') return c;
        }

        return key switch
        {
            "ENTER" or "RETURN" => 0x0D,
            "TAB" => 0x09,
            "ESC" or "ESCAPE" => 0x1B,
            "SPACE" => 0x20,
            "BACKSPACE" => 0x08,
            "DELETE" or "DEL" => 0x2E,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            "HOME" => 0x24,
            "END" => 0x23,
            "PAGEUP" or "PGUP" => 0x21,
            "PAGEDOWN" or "PGDN" => 0x22,
            "PRINTSCREEN" => 0x2C,
            "F1" => 0x70,
            "F2" => 0x71,
            "F3" => 0x72,
            "F4" => 0x73,
            "F5" => 0x74,
            "F6" => 0x75,
            "F7" => 0x76,
            "F8" => 0x77,
            "F9" => 0x78,
            "F10" => 0x79,
            "F11" => 0x7A,
            "F12" => 0x7B,
            "VOLUMEUP" => 0xAF,
            "VOLUMEDOWN" => 0xAE,
            "MUTE" => 0xAD,
            "PLAYPAUSE" => 0xB3,
            "NEXTTRACK" => 0xB0,
            "PREVTRACK" => 0xB1,
            _ => 0
        };
    }

    private void MoveAbsoluteOnMonitor(float normX, float normY, AppSettings settings)
    {
        var bounds = GetActiveMonitorBounds(settings.SelectedMonitorIndex);
        var (px, py) = CoordinateMapper.MapNormalizedToMonitor(normX, normY, bounds, settings.Calibration);
        MoveAbsolutePixels(px, py);
    }

    private static void MoveAbsolutePixels(int px, int py)
    {
        var vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
        var vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
        var vw = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
        var vh = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));

        var absX = (int)Math.Round((px - vx) * 65535.0 / Math.Max(1, vw - 1));
        var absY = (int)Math.Round((py - vy) * 65535.0 / Math.Max(1, vh - 1));
        SendMouseInput(absX, absY, 0, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK);
    }

    private MonitorBounds GetActiveMonitorBounds(int monitorIndex)
    {
        var monitors = _displayService.EnumerateMonitors();
        if (monitors.Count == 0)
            return new MonitorBounds(0, 0, 1920, 1080);

        var m = monitorIndex >= 0 && monitorIndex < monitors.Count ? monitors[monitorIndex] : monitors[0];
        return new MonitorBounds(m.Left, m.Top, m.Width, m.Height);
    }

    private void EnsureSyntheticPenDevice()
    {
        if (_syntheticPenAttempted) return;
        _syntheticPenAttempted = true;
        try
        {
            _syntheticPenHandle = CreateSyntheticPointerDevice(PT_PEN, 1, POINTER_FEEDBACK_DEFAULT);
        }
        catch
        {
            _syntheticPenHandle = IntPtr.Zero;
        }
    }

    private bool TryInjectWindowsInkPen(StylusEventPacket evt, int px, int py, float pressure)
    {
        try
        {
            uint flags = evt.Action switch
            {
                StylusAction.Hover => POINTER_FLAG_INRANGE | POINTER_FLAG_UPDATE,
                StylusAction.Down => POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_DOWN | POINTER_FLAG_PRIMARY,
                StylusAction.Move => POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_UPDATE | POINTER_FLAG_PRIMARY,
                StylusAction.Up => POINTER_FLAG_INRANGE | POINTER_FLAG_UP,
                StylusAction.Cancel => POINTER_FLAG_CANCELED | POINTER_FLAG_UP,
                _ => POINTER_FLAG_NONE
            };

            uint penFlags = 0;
            if ((evt.Buttons & 1) != 0) penFlags |= PEN_FLAG_BARREL;
            if (evt.ToolType == StylusToolType.Eraser) penFlags |= PEN_FLAG_ERASER | PEN_FLAG_INVERTED;

            uint penMask = PEN_MASK_PRESSURE | PEN_MASK_ROTATION | PEN_MASK_TILT_X | PEN_MASK_TILT_Y;

            var info = new POINTER_TYPE_INFO
            {
                type = PT_PEN,
                penInfo = new POINTER_PEN_INFO
                {
                    pointerInfo = new POINTER_INFO
                    {
                        pointerType = PT_PEN,
                        pointerId = evt.ContactId == 0 ? 1u : evt.ContactId,
                        pointerFlags = flags,
                        ptPixelLocation = new POINT { x = px, y = py }
                    },
                    penFlags = penFlags,
                    penMask = penMask,
                    pressure = (uint)Math.Clamp((int)Math.Round(pressure * 1024f), 0, 1024),
                    rotation = (uint)Math.Clamp((int)Math.Round(evt.Orientation), 0, 359),
                    tiltX = Math.Clamp((int)Math.Round(evt.TiltX), -90, 90),
                    tiltY = Math.Clamp((int)Math.Round(evt.TiltY), -90, 90)
                }
            };

            return InjectSyntheticPointerInput(_syntheticPenHandle, [info], 1);
        }
        catch
        {
            return false;
        }
    }

    private static uint ButtonToDownFlag(PointerButton b) => b switch
    {
        PointerButton.Right => MOUSEEVENTF_RIGHTDOWN,
        PointerButton.Middle => MOUSEEVENTF_MIDDLEDOWN,
        _ => MOUSEEVENTF_LEFTDOWN
    };

    private static uint ButtonToUpFlag(PointerButton b) => b switch
    {
        PointerButton.Right => MOUSEEVENTF_RIGHTUP,
        PointerButton.Middle => MOUSEEVENTF_MIDDLEUP,
        _ => MOUSEEVENTF_LEFTUP
    };

    private static void SendMouseInput(int dx, int dy, uint mouseData, uint flags)
    {
        var input = new INPUT
        {
            type = INPUT_MOUSE,
            u = new InputUnion
            {
                mi = new MOUSEINPUT
                {
                    dx = dx,
                    dy = dy,
                    mouseData = mouseData,
                    dwFlags = flags
                }
            }
        };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    private static void SendVirtualKey(ushort vk, bool keyUp)
    {
        var flags = keyUp ? KEYEVENTF_KEYUP : 0u;
        if (vk is >= 0x21 and <= 0x2E or 0x5B or 0x5C)
            flags |= KEYEVENTF_EXTENDEDKEY;

        var input = new INPUT
        {
            type = INPUT_KEYBOARD,
            u = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = vk,
                    dwFlags = flags
                }
            }
        };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    private static void SendUnicodeText(string text)
    {
        var inputs = new List<INPUT>(text.Length * 2);
        foreach (var ch in text)
        {
            inputs.Add(new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE } }
            });
            inputs.Add(new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP } }
            });
        }
        if (inputs.Count > 0)
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    public void Dispose()
    {
        if (_syntheticPenHandle != IntPtr.Zero)
        {
            try { DestroySyntheticPointerDevice(_syntheticPenHandle); } catch { }
            _syntheticPenHandle = IntPtr.Zero;
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateSyntheticPointerDevice(uint pointerType, uint maxCount, uint mode);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool InjectSyntheticPointerInput(IntPtr device, POINTER_TYPE_INFO[] pointerInfo, uint count);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern void DestroySyntheticPointerDevice(IntPtr device);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINTER_INFO
    {
        public uint pointerType;
        public uint pointerId;
        public uint frameId;
        public uint pointerFlags;
        public IntPtr sourceDevice;
        public IntPtr hwndTarget;
        public POINT ptPixelLocation;
        public POINT ptHimetricLocation;
        public POINT ptPixelLocationRaw;
        public POINT ptHimetricLocationRaw;
        public uint dwTime;
        public uint historyCount;
        public int inputData;
        public uint dwKeyStates;
        public ulong PerformanceCount;
        public int ButtonChangeType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINTER_PEN_INFO
    {
        public POINTER_INFO pointerInfo;
        public uint penFlags;
        public uint penMask;
        public uint pressure;
        public uint rotation;
        public int tiltX;
        public int tiltY;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct POINTER_TYPE_INFO
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public POINTER_PEN_INFO penInfo;
    }
}
