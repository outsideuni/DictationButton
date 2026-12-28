using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class Native
{
    internal const int WsExToolWindow = 0x00000080;
    internal const int WsExLayered = 0x00080000;
    internal const int WsExNoActivate = 0x08000000;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction
    {
        public byte Operation;
        public byte Flags;
        public byte SourceAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Key;
        public ushort Character;
        public uint Flags;
        public uint Time;
        public UIntPtr Extra;
    }

    /// <summary>INPUT for 64 bit: the keyboard part starts at byte 8, the mouse variant sets the size.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Kind;
        [FieldOffset(8)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public int Size;
        public int Time;
    }

    private delegate bool WindowCheck(IntPtr window, IntPtr extra);

    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowCheck check, IntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr first, IntPtr second);
    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr context);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr context);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr context);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr context, IntPtr item);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Point position, ref Size size, IntPtr source, ref Point sourcePosition, int key, ref BlendFunction blend, int flags);

    /// <summary>Marks every input of the app, so the input watcher can tell it from real keys.</summary>
    internal static readonly IntPtr Signature = new IntPtr(0x4B4E4F50);

    /// <summary>How long nobody has used the mouse or the keyboard.</summary>
    internal static TimeSpan IdleTime()
    {
        var info = new LastInput { Size = Marshal.SizeOf(typeof(LastInput)) };
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)(Environment.TickCount - info.Time))) : TimeSpan.Zero;
    }

    /// <summary>Ctrl, Alt or Windows is down. Typed text would then trigger commands.</summary>
    internal static bool IsCommandKeyDown()
    {
        foreach (int key in new[] { 0x11, 0x12, 0x5B, 0x5C })
            if (GetAsyncKeyState(key) < 0) return true;
        return false;
    }

    /// <summary>Deletes characters before the cursor and types text without touching the clipboard.</summary>
    internal static bool Type(int delete, string text)
    {
        var inputs = new Input[(delete + text.Length) * 2];
        for (int i = 0; i < inputs.Length; i++)
        {
            uint up = i % 2 == 0 ? 0u : 2u; // KEYEVENTF_KEYUP
            inputs[i].Kind = 1;
            inputs[i].Keyboard.Extra = new UIntPtr((uint)Signature.ToInt32());
            if (i / 2 < delete)
            {
                inputs[i].Keyboard.Key = 8;
                inputs[i].Keyboard.Flags = up;
            }
            else
            {
                inputs[i].Keyboard.Character = text[i / 2 - delete];
                inputs[i].Keyboard.Flags = 4u | up; // KEYEVENTF_UNICODE
            }
        }
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input))) == inputs.Length;
    }

    /// <summary>Presses the keys one after another and releases them in reverse order.</summary>
    internal static void PressKeys(params byte[] keys)
    {
        foreach (byte key in keys) { keybd_event(key, 0, 0, UIntPtr.Zero); Thread.Sleep(20); }
        for (int i = keys.Length - 1; i >= 0; i--) { keybd_event(keys[i], 0, 2, UIntPtr.Zero); Thread.Sleep(20); }
    }

    /// <summary>Asks windows with this title to close if they belong to this app or its earlier version.</summary>
    internal static void CloseWindows(string title)
    {
        EnumWindows(delegate(IntPtr window, IntPtr extra)
        {
            var text = new StringBuilder(64);
            GetWindowText(window, text, text.Capacity);
            if (text.ToString() != title) return true;
            int id;
            GetWindowThreadProcessId(window, out id);
            try
            {
                // An Explorer window for a folder with this name has the same title and stays open.
                using (Process process = Process.GetProcessById(id))
                    if (process.ProcessName.StartsWith("DictationButton", StringComparison.OrdinalIgnoreCase)
                        || process.ProcessName.StartsWith("Diktier-Knopf", StringComparison.OrdinalIgnoreCase))
                        PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
            }
            catch (ArgumentException)
            {
                // The program just ended by itself.
            }
            return true;
        }, IntPtr.Zero);
    }

    /// <summary>Draws a window with soft, transparent edges.</summary>
    internal static void SetLayeredImage(IntPtr window, Bitmap image, Point position)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr bitmap = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;
        try
        {
            bitmap = image.GetHbitmap(Color.FromArgb(0));
            previous = SelectObject(memory, bitmap);
            Size size = image.Size;
            Point origin = Point.Empty;
            var blend = new BlendFunction { SourceAlpha = 255, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(window, screen, ref position, ref size, memory, ref origin, 0, ref blend, 2))
                throw new Win32Exception();
        }
        finally
        {
            if (previous != IntPtr.Zero) SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
