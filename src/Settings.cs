using System;
using System.IO;

/// <summary>Remembers the speech recognition and the position of the button in settings.txt.</summary>
internal sealed class Settings
{
    internal const string Parakeet = "parakeet";
    internal const string Windows = "windows";
    internal const string OpenAi = "openai";

    private static readonly string AppFolder = AppDomain.CurrentDomain.BaseDirectory;

    /// <summary>The folder of the app or, if that is read-only, one in the user profile.</summary>
    internal static readonly string Folder = IsWritable(AppFolder) ? AppFolder
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Program.Name);

    private static readonly string FilePath = Path.Combine(Folder, "settings.txt");

    internal string Mode = Parakeet;
    internal int? X;
    internal int? Y;

    internal Settings()
    {
        if (!File.Exists(FilePath)) return;
        try
        {
            foreach (string line in File.ReadAllLines(FilePath))
            {
                string[] parts = line.Split('=');
                if (parts.Length != 2) continue;
                string value = parts[1].Trim();
                int number;
                if (parts[0] == "mode" && (value == Windows || value == OpenAi)) Mode = value;
                if (parts[0] == "x" && int.TryParse(value, out number)) X = number;
                if (parts[0] == "y" && int.TryParse(value, out number)) Y = number;
            }
        }
        catch (IOException)
        {
            // Then the defaults apply.
        }
    }

    internal void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, "mode=" + Mode + "\r\nx=" + X + "\r\ny=" + Y + "\r\n");
        }
        catch (IOException)
        {
            // The button also works without a remembered position.
        }
    }

    private static bool IsWritable(string folder)
    {
        try
        {
            using (File.Create(Path.Combine(folder, "write-test.tmp"), 1, FileOptions.DeleteOnClose)) return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }
}
