using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

/// <summary>Pastes text into the active field through the clipboard and restores the clipboard afterwards.</summary>
internal static class ClipboardPaste
{
    private const byte Ctrl = 0x11;
    private const byte V = 0x56;

    /// <returns>false if another program is blocking the clipboard.</returns>
    internal static bool Paste(string text)
    {
        DataObject previous = Backup();
        try
        {
            Clipboard.SetDataObject(WithoutHistory(text), true, 10, 50);
        }
        catch (ExternalException)
        {
            return false;
        }
        Thread.Sleep(50);
        Native.PressKeys(Ctrl, V);
        var later = new System.Windows.Forms.Timer { Interval = 800 };
        later.Tick += delegate
        {
            later.Dispose();
            try
            {
                // If something new was copied in the meantime, it stays untouched.
                if (Clipboard.GetText() != text) return;
                if (previous == null) Clipboard.Clear();
                else Clipboard.SetDataObject(previous, true, 10, 50);
            }
            catch (ExternalException)
            {
                // Then the dictation stays in the clipboard.
            }
        };
        later.Start();
        return true;
    }

    /// <summary>Puts text into the clipboard so it can be pasted by hand.</summary>
    internal static bool Put(string text)
    {
        try
        {
            Clipboard.SetDataObject(WithoutHistory(text), true, 10, 50);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    /// <summary>Dictations shouldn't end up in the clipboard history of Windows.</summary>
    private static DataObject WithoutHistory(string text)
    {
        var data = new DataObject();
        data.SetText(text);
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
        return data;
    }

    private static DataObject Backup()
    {
        try
        {
            IDataObject content = Clipboard.GetDataObject();
            if (content == null || content.GetFormats().Length == 0) return null;
            var copy = new DataObject();
            foreach (string format in new[] { DataFormats.UnicodeText, DataFormats.Html, DataFormats.Rtf })
            {
                object value = content.GetData(format, false);
                if (value != null) copy.SetData(format, value);
            }
            Image image = Clipboard.GetImage();
            if (image != null) copy.SetImage(image);
            StringCollection files = Clipboard.GetFileDropList();
            if (files != null && files.Count > 0) copy.SetFileDropList(files);
            return copy.GetFormats().Length == 0 ? null : copy;
        }
        catch (ExternalException)
        {
            return null;
        }
    }
}
