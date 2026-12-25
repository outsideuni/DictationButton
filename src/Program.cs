using System;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    internal const string Name = "Dictation Button";

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var single = new Mutex(false, Name))
        {
            if (!TakeOver(single))
            {
                MessageBox.Show("Dictation Button is already running but doesn't respond.\n\nEnd it in Task Manager, then start it again.",
                    Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Application.Run(new DictationButton());
            single.ReleaseMutex();
        }
    }

    /// <summary>A new instance replaces a running one. After an update, the new version starts right away.</summary>
    private static bool TakeOver(Mutex single)
    {
        // Until version 2.3 the app had a German name.
        Native.CloseWindows("Diktier-Knopf");
        try
        {
            if (single.WaitOne(0)) return true;
            Native.CloseWindows(Name);
            return single.WaitOne(8000);
        }
        catch (AbandonedMutexException)
        {
            // The old instance ended without cleaning up. Its place is free anyway.
            return true;
        }
    }
}
