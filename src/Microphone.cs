using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

/// <summary>Records the default microphone at 16 kHz mono. The audio stays in memory.</summary>
internal sealed class Microphone
{
    internal const int Rate = 16000;
    private const int BufferCount = 8;
    private const int BufferBytes = Rate * 2 / 20;
    private const uint Done = 1;
    private const uint Queued = 16;
    /// <summary>A microphone without any audio for this long is gone, for example after standby or when it was unplugged.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Format
    {
        public short Tag;
        public short Channels;
        public int Rate;
        public int BytesPerSecond;
        public short Block;
        public short Bits;
        public short Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public IntPtr Data;
        public uint Length;
        public uint Recorded;
        public IntPtr User;
        public uint Flags;
        public uint Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveInOpen(out IntPtr device, int number, ref Format format, IntPtr signal, IntPtr instance, int flags);
    [DllImport("winmm.dll")]
    private static extern int waveInPrepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")]
    private static extern int waveInUnprepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")]
    private static extern int waveInAddBuffer(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")]
    private static extern int waveInStart(IntPtr device);
    [DllImport("winmm.dll")]
    private static extern int waveInReset(IntPtr device);
    [DllImport("winmm.dll")]
    private static extern int waveInClose(IntPtr device);

    private static readonly int HeaderBytes = Marshal.SizeOf(typeof(Header));

    private readonly AutoResetEvent signal = new AutoResetEvent(false);
    private readonly List<float> audio = new List<float>(Rate * 60);
    private readonly IntPtr[] headers = new IntPtr[BufferCount];
    private IntPtr device;
    private readonly Thread thread;
    private volatile bool running = true;
    private volatile float level;
    private volatile bool lost;

    /// <summary>Volume of the last twentieth of a second, 0 to 1.</summary>
    internal float Level { get { return level; } }

    /// <summary>The microphone is gone. As soon as there is one again, the recording continues.</summary>
    internal bool IsLost { get { return lost; } }

    internal Microphone()
    {
        int error = Open();
        if (error != 0)
        {
            signal.Dispose();
            throw new InvalidOperationException("No microphone found, or access to it is blocked (code " + error + ").");
        }
        thread = new Thread(Read) { IsBackground = true, Name = "Microphone", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    /// <returns>0 or the error code of Windows.</returns>
    private int Open()
    {
        var format = new Format { Tag = 1, Channels = 1, Rate = Rate, BytesPerSecond = Rate * 2, Block = 2, Bits = 16 };
        int error = waveInOpen(out device, -1, ref format, signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000);
        if (error != 0)
        {
            device = IntPtr.Zero;
            return error;
        }
        for (int i = 0; i < BufferCount; i++)
        {
            headers[i] = Marshal.AllocHGlobal(HeaderBytes + BufferBytes);
            Marshal.StructureToPtr(new Header { Data = headers[i] + HeaderBytes, Length = BufferBytes }, headers[i], false);
            waveInPrepareHeader(device, headers[i], HeaderBytes);
            waveInAddBuffer(device, headers[i], HeaderBytes);
        }
        error = waveInStart(device);
        if (error != 0) Close();
        return error;
    }

    /// <summary>Ends the recording. The last audio stays available.</summary>
    internal void Stop()
    {
        running = false;
        if (thread.IsAlive) signal.Set();
        thread.Join();
    }

    /// <summary>Returns the audio since the last call.</summary>
    internal float[] Take()
    {
        lock (audio)
        {
            float[] samples = audio.ToArray();
            audio.Clear();
            return samples;
        }
    }

    private void Read()
    {
        int next = 0;
        DateTime last = DateTime.UtcNow;
        while (running)
        {
            signal.WaitOne(200);
            bool works = device != IntPtr.Zero;
            while (running && works && Collect(headers[next]))
            {
                // A buffer that isn't accepted would be read again and again.
                works = waveInAddBuffer(device, headers[next], HeaderBytes) == 0;
                next = (next + 1) % BufferCount;
                last = DateTime.UtcNow;
                lost = false;
            }
            if (!running || works && DateTime.UtcNow - last < Patience) continue;
            level = 0;
            lost = true;
            if (device != IntPtr.Zero) Close();
            if (Open() == 0) next = 0;
            else Thread.Sleep(500);
            last = DateTime.UtcNow;
        }
        if (device != IntPtr.Zero)
        {
            // Also returns the buffer in progress. Otherwise the last word would be missing.
            waveInReset(device);
            for (int i = 0; i < BufferCount; i++) Collect(headers[(next + i) % BufferCount]);
            Close();
        }
        signal.Dispose();
    }

    private bool Collect(IntPtr pointer)
    {
        var header = (Header)Marshal.PtrToStructure(pointer, typeof(Header));
        if ((header.Flags & Done) == 0) return false;
        float peak = 0;
        lock (audio)
        {
            for (int i = 0; i + 1 < header.Recorded; i += 2)
            {
                float value = Marshal.ReadInt16(header.Data, i) / 32768f;
                peak = Math.Max(peak, Math.Abs(value));
                audio.Add(value);
            }
        }
        level = peak;
        return true;
    }

    private void Close()
    {
        waveInReset(device);
        foreach (IntPtr header in headers)
        {
            waveInUnprepareHeader(device, header, HeaderBytes);
            // A driver that still holds the buffer may write into it later.
            if ((((Header)Marshal.PtrToStructure(header, typeof(Header))).Flags & Queued) == 0) Marshal.FreeHGlobal(header);
        }
        waveInClose(device);
        device = IntPtr.Zero;
    }
}
