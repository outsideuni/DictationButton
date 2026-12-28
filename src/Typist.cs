using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Keeps the text field in step with the dictation and corrects words it has already typed.</summary>
internal sealed class Typist
{
    private readonly HashSet<IntPtr> known = new HashSet<IntPtr>();
    private IntPtr target;
    private string wanted = "";
    private string typed = "";
    private int fixedLength;

    /// <summary>Text that couldn't be typed yet.</summary>
    internal string Pending { get { return wanted.Substring(CommonLength()); } }

    /// <summary>Any text has arrived at all.</summary>
    internal bool HasStarted { get; private set; }

    /// <summary>Since the last hold, words were added that could still change.</summary>
    internal bool CanChange { get { return typed.Length > fixedLength; } }

    /// <summary>The text field doesn't show the latest text yet.</summary>
    internal bool IsBehind { get { return wanted != typed; } }

    /// <summary>Remembers the text without typing it. It waits for the next text field.</summary>
    internal void Expect(string text)
    {
        wanted = text;
        if (text != "") HasStarted = true;
    }

    /// <summary>Types what is missing. After a switch to another window, call <see cref="Hold"/> first.</summary>
    /// <param name="window">The window with the text field. If another one is active by now, the text waits.</param>
    internal void Write(IntPtr window)
    {
        if (!IsBehind || Native.GetForegroundWindow() != window || Native.IsCommandKeyDown()) return;
        int common = CommonLength();
        int delete = typed.Length - common;
        if (window != target && delete > 0) return;
        string text = wanted.Substring(common);
        // The gap before the next word belongs to the text in the window before.
        if (!known.Contains(window)) text = text.TrimStart(' ');
        if (!Native.Type(delete, text)) return;
        typed = wanted;
        target = window;
        known.Add(window);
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

    /// <summary>Forgets the words that found no text field and starts a new text at the cursor.</summary>
    internal void Restart()
    {
        wanted = typed = "";
        fixedLength = 0;
    }

    private int CommonLength()
    {
        int common = 0;
        while (common < wanted.Length && common < typed.Length && wanted[common] == typed[common]) common++;
        return common;
    }
}
