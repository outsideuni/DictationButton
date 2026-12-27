using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

/// <summary>
/// Finds out whether the cursor is in a text field, so the dictation only types where text belongs.
/// Windows only tells what kind of control has the focus. The app never asks for its content.
/// </summary>
internal sealed class TextField
{
    private enum Answer { Yes, No, Unknown }

    /// <summary>A program that doesn't respond must not hold up the dictation.</summary>
    private const int Patience = 600;
    /// <summary>Web pages nest deeply. Further up, the search for the window ends.</summary>
    private const int MaxDepth = 100;

    [StructLayout(LayoutKind.Sequential)]
    private struct ThreadInfo
    {
        public int Size;
        public int Flags;
        public IntPtr Active;
        public IntPtr Focus;
        public IntPtr Capture;
        public IntPtr Menu;
        public IntPtr Move;
        public IntPtr Caret;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread, ref ThreadInfo info);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);

    /// <summary>In this window, you turned on the dictation yourself. That counts if Windows can't tell what has the focus.</summary>
    private readonly IntPtr chosen;
    private Task<Answer> running;

    internal TextField(IntPtr chosen)
    {
        this.chosen = chosen;
    }

    /// <summary>Whether text can be typed into the active window right now.</summary>
    internal async Task<bool> IsActive(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        Answer answer = Answer.Unknown;
        // An answer that came too late may belong to another window. Only one question is open at a time.
        if (running == null || running.IsCompleted)
        {
            running = Task.Run(() => Ask(window));
            if (await Task.WhenAny(running, Task.Delay(Patience)) == running) answer = running.Result;
        }
        return answer == Answer.Yes || answer == Answer.Unknown && window == chosen;
    }

    private static Answer Ask(IntPtr window)
    {
        var info = new ThreadInfo { Size = Marshal.SizeOf(typeof(ThreadInfo)) };
        GetGUIThreadInfo(GetWindowThreadProcessId(window, IntPtr.Zero), ref info);
        // Older programs show the blinking cursor of Windows in their text fields.
        if (info.Caret != IntPtr.Zero) return Answer.Yes;
        try
        {
            AutomationElement element = AutomationElement.FocusedElement;
            // Browsers in the background sometimes claim the focus too.
            if (element != null && IsInside(element, window)) return Judge(element);
            if (info.Focus == IntPtr.Zero) return Answer.Unknown;
            element = AutomationElement.FromHandle(info.Focus);
            Answer answer = Judge(element);
            if (answer == Answer.Yes || answer == Answer.No && element.Current.ControlType != ControlType.Document) return answer;
            return Judge(element.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true)));
        }
        catch (Exception error)
        {
            // The control is gone, or its program doesn't answer.
            if (!(error is ElementNotAvailableException || error is InvalidOperationException || error is ArgumentException
                || error is COMException || error is TimeoutException || error is UnauthorizedAccessException)) throw;
            return Answer.Unknown;
        }
    }

    private static bool IsInside(AutomationElement element, IntPtr window)
    {
        for (int i = 0; i < MaxDepth && element != null; i++)
        {
            if (element.Current.NativeWindowHandle == window.ToInt32()) return true;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }
        return false;
    }

    private static Answer Judge(AutomationElement element)
    {
        if (element == null) return Answer.Unknown;
        ControlType type = element.Current.ControlType;
        object pattern;
        bool hasText = element.TryGetCurrentPattern(TextPattern.Pattern, out pattern);
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
        {
            bool writable = !((ValuePattern)pattern).Current.IsReadOnly;
            if (type == ControlType.Edit || type == ControlType.Document || type == ControlType.ComboBox
                || type == ControlType.DataItem || type == ControlType.Custom) return writable ? Answer.Yes : Answer.No;
        }
        else if (type == ControlType.Edit || type == ControlType.Document && hasText)
        {
            return Answer.Yes;
        }
        // Editable areas of web pages without a name for screen readers.
        if (type == ControlType.Group && hasText && element.Current.IsKeyboardFocusable) return Answer.Yes;
        return type == ControlType.Pane || type == ControlType.Window || type == ControlType.Custom
            || type == ControlType.Group || type == ControlType.Document ? Answer.Unknown : Answer.No;
    }
}
