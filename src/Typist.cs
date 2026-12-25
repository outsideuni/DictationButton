using System;
using System.Linq;

/// <summary>Keeps the text field in step with the dictation and corrects words it has already typed.</summary>
internal sealed class Typist
{
    private IntPtr target;
    private string wanted = "";
    private string typed = "";
    private int fixedLength;

    /// <summary>Text that couldn't be typed yet.</summary>
    internal string Pending { get { return wanted.Substring(CommonLength()); } }

    /// <summary>Any text has arrived at all.</summary>
    internal bool HasStarted { get { return wanted != ""; } }

    /// <summary>Since the last hold, words were added that could still change.</summary>
    internal bool CanChange { get { return typed.Length > fixedLength; } }

    /// <summary>After a switch to another window, the text waits so it doesn't end up in the wrong field.</summary>
    internal void Write(string text)
    {
        wanted = text;
        if (wanted == typed) return;
        IntPtr active = Native.GetForegroundWindow();
        if (target == IntPtr.Zero) target = active;
        if (active != target || active == IntPtr.Zero || Native.IsCommandKeyDown()) return;
        int common = CommonLength();
        if (Native.Type(typed.Length - common, wanted.Substring(common))) typed = wanted;
    }

    /// <summary>Tries again to type waiting text.</summary>
    internal void Retry()
    {
        Write(wanted);
    }

    /// <summary>The cursor may be somewhere else now. From here on, the app deletes nothing before this point.</summary>
    internal void Hold(string text)
    {
        // A waiting correction is dropped. The dictation continues after the same number of words.
        if (!text.StartsWith(typed, StringComparison.Ordinal))
            typed = string.Join(" ", text.Split(' ').Take(typed.Split(' ').Length));
        wanted = text;
        fixedLength = typed.Length;
    }

    private int CommonLength()
    {
        int common = 0;
        while (common < wanted.Length && common < typed.Length && wanted[common] == typed[common]) common++;
        return common;
    }
}
