using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

/// <summary>Downloads the speech model. An interrupted download continues later where it stopped.</summary>
internal sealed class SpeechModel
{
    private const string Source = "https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/resolve/47ae16ffe8296c615b38407145d645adf5f9e8c0/";
    private const int MaxAttempts = 20;

    private sealed class ModelFile
    {
        internal string Name;
        internal long Bytes;
        internal string Sha256;
        internal string FilePath { get { return Path.Combine(Folder, Name); } }
    }

    private static readonly ModelFile[] Files =
    {
        new ModelFile { Name = "tokens.txt", Bytes = 93939, Sha256 = "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d" },
        new ModelFile { Name = "joiner.int8.onnx", Bytes = 6355277, Sha256 = "cbd02f3696e9944970111fb439d9c3fd365a80374565f13f2b9c7007d253fc98" },
        new ModelFile { Name = "decoder.int8.onnx", Bytes = 11845274, Sha256 = "0222a86147299d4dee90edf95b6d13827edb42ad8b7c9cf0b2582f030937c0b5" },
        new ModelFile { Name = "encoder.int8.onnx", Bytes = 653312901, Sha256 = "269c3819b33395c9a85b68afa6378d76cb52ccb2f38cb9e657285c23e0a1ebe8" }
    };

    internal static readonly string Folder = Path.Combine(Settings.Folder, "model");

    private volatile bool paused;
    private long done;

    internal static bool IsPresent
    {
        get
        {
            foreach (ModelFile file in Files)
            {
                var info = new FileInfo(file.FilePath);
                if (!info.Exists || info.Length != file.Bytes) return false;
            }
            return true;
        }
    }

    private static long Total
    {
        get
        {
            long sum = 0;
            foreach (ModelFile file in Files) sum += file.Bytes;
            return sum;
        }
    }

    internal static int Megabytes { get { return (int)(Total / 1000000); } }

    internal float Progress { get { return Interlocked.Read(ref done) / (float)Total; } }

    internal void Pause()
    {
        paused = true;
    }

    internal void Download()
    {
        Directory.CreateDirectory(Folder);
        long before = 0;
        foreach (ModelFile file in Files)
        {
            var info = new FileInfo(file.FilePath);
            if (!info.Exists || info.Length != file.Bytes) Download(file, before);
            before += file.Bytes;
            Interlocked.Exchange(ref done, before);
        }
    }

    private void Download(ModelFile file, long before)
    {
        string part = file.FilePath + ".part";
        for (int attempt = 1; ; attempt++)
        {
            long size = File.Exists(part) ? new FileInfo(part).Length : 0;
            try
            {
                if (size < file.Bytes) Transfer(file, part, size, before);
                break;
            }
            catch (Exception error)
            {
                if (!(error is WebException || error is IOException)) throw;
                // If anything arrived since the last attempt, the connection is only shaky.
                if (File.Exists(part) && new FileInfo(part).Length > size) attempt = 0;
                if (attempt >= MaxAttempts) throw;
                for (int i = 0; i < 30; i++)
                {
                    ThrowIfPaused();
                    Thread.Sleep(100);
                }
            }
        }
        if (Checksum(part) != file.Sha256)
        {
            File.Delete(part);
            throw new InvalidDataException("The file " + file.Name + " arrived damaged. Please try again.");
        }
        File.Delete(file.FilePath);
        File.Move(part, file.FilePath);
    }

    private void Transfer(ModelFile file, string part, long size, long before)
    {
        var request = (HttpWebRequest)WebRequest.Create(Source + file.Name);
        request.UserAgent = "DictationButton";
        request.Timeout = 30000;
        request.ReadWriteTimeout = 30000;
        if (size > 0) request.AddRange(size);
        using (var response = (HttpWebResponse)request.GetResponse())
        using (Stream source = response.GetResponseStream())
        {
            // If the server doesn't answer with the rest, the file starts over.
            bool resumes = response.StatusCode == HttpStatusCode.PartialContent;
            if (!resumes) size = 0;
            using (var target = new FileStream(part, resumes ? FileMode.Append : FileMode.Create, FileAccess.Write))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (paused) request.Abort();
                    ThrowIfPaused();
                    target.Write(buffer, 0, read);
                    size += read;
                    Interlocked.Exchange(ref done, before + size);
                }
            }
        }
        if (size < file.Bytes) throw new IOException("The connection was lost.");
    }

    private void ThrowIfPaused()
    {
        if (paused) throw new OperationCanceledException();
    }

    private static string Checksum(string path)
    {
        using (var sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
