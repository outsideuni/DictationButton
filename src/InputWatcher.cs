using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

/// <summary>
/// Notices during a dictation that someone types or clicks. From then on, the app must not delete anything.
/// It only remembers that something was pressed and whether the last key left a gap, never which key it was.
/// </summary>
internal sealed class InputWatcher : IDisposable
{
    private const int KeyboardHook = 13;
    private const int MouseHook = 14;
    private const int KeyDown = 0x100;
    private const int SystemKeyDown = 0x104;

    private delegate IntPtr Hook(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int kind, Hook hook, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);

    private static readonly int OwnProcess = Process.GetCurrentProcess().Id;

    // The fields keep the callbacks alive as long as Windows calls them.
    private readonly Hook onKey;
    private readonly Hook onMouse;
    private readonly IntPtr keyboard;
    private readonly IntPtr mouse;
    private bool disturbed;
    private DateTime lastInput;

    /// <summary>The last input was a space, a tab or a new line. After that, no gap is needed.</summary>
    internal bool LeftGap { get; private set; }

    internal InputWatcher()
    {
        onKey = Key;
        onMouse = Mouse;
        IntPtr module = GetModuleHandle(null);
        keyboard = SetWindowsHookEx(KeyboardHook, onKey, module, 0);
        mouse = SetWindowsHookEx(MouseHook, onMouse, module, 0);
    }

    /// <summary>Something was pressed that <see cref="Poll"/> hasn't reported yet.</summary>
    internal bool HasNews { get { return disturbed; } }

    /// <summary>A click needs a moment until the other program has moved the cursor.</summary>
    internal bool IsCalm { get { return DateTime.UtcNow - lastInput > TimeSpan.FromMilliseconds(150); } }

    /// <summary>The time since the last input in seconds.</summary>
    internal float Age { get { return (float)Math.Min(3600, Math.Max(0, (DateTime.UtcNow - lastInput).TotalSeconds)); } }

    /// <summary>Returns whether anything was pressed since the last call.</summary>
    internal bool Poll()
    {
        bool answer = disturbed;
        disturbed = false;
        return answer;
    }

    public void Dispose()
    {
        UnhookWindowsHookEx(keyboard);
        UnhookWindowsHookEx(mouse);
    }

    private IntPtr Key(int code, IntPtr message, IntPtr data)
    {
        bool pressed = message == (IntPtr)KeyDown || message == (IntPtr)SystemKeyDown;
        if (code >= 0 && pressed && Marshal.ReadIntPtr(data, 16) != Native.Signature && !IsModifier(Marshal.ReadInt32(data)))
        {
            int key = Marshal.ReadInt32(data);
            // Alt + Tab switches windows and types nothing.
            LeftGap = message == (IntPtr)KeyDown && (key == 0x20 || key == 0x09 || key == 0x0D);
            disturbed = true;
            lastInput = DateTime.UtcNow;
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private IntPtr Mouse(int code, IntPtr message, IntPtr data)
    {
        int kind = (int)message;
        if (code >= 0 && (kind == 0x201 || kind == 0x204 || kind == 0x207))
        {
            int process;
            GetWindowThreadProcessId(WindowFromPoint(new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4))), out process);
            // A click on the button itself leaves the cursor where it is.
            if (process != OwnProcess)
            {
                LeftGap = false;
                disturbed = true;
                lastInput = DateTime.UtcNow;
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    /// <summary>Shift, Ctrl, Alt and Windows alone don't move the cursor.</summary>
    private static bool IsModifier(int key)
    {
        return key >= 0x10 && key <= 0x12 || key >= 0xA0 && key <= 0xA5 || key == 0x5B || key == 0x5C;
    }
}
