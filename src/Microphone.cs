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
    private readonly IntPtr device;
    private readonly Thread thread;
    private volatile bool running = true;
    private volatile float level;

    /// <summary>Volume of the last twentieth of a second, 0 to 1.</summary>
    internal float Level { get { return level; } }

    internal Microphone()
    {
        var format = new Format { Tag = 1, Channels = 1, Rate = Rate, BytesPerSecond = Rate * 2, Block = 2, Bits = 16 };
        int error = waveInOpen(out device, -1, ref format, signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000);
        if (error != 0) throw new InvalidOperationException("No microphone found, or access to it is blocked (code " + error + ").");
        for (int i = 0; i < BufferCount; i++)
        {
            headers[i] = Marshal.AllocHGlobal(HeaderBytes + BufferBytes);
            Marshal.StructureToPtr(new Header { Data = headers[i] + HeaderBytes, Length = BufferBytes }, headers[i], false);
            waveInPrepareHeader(device, headers[i], HeaderBytes);
            waveInAddBuffer(device, headers[i], HeaderBytes);
        }
        error = waveInStart(device);
        if (error != 0)
        {
            Close();
            throw new InvalidOperationException("The microphone doesn't start (code " + error + ").");
        }
        thread = new Thread(Read) { IsBackground = true, Name = "Microphone", Priority = ThreadPriority.AboveNormal };
        thread.Start();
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
        while (running)
        {
            signal.WaitOne(200);
            while (running && Collect(headers[next]))
            {
                waveInAddBuffer(device, headers[next], HeaderBytes);
                next = (next + 1) % BufferCount;
            }
        }
        // Also returns the buffer in progress. Otherwise the last word would be missing.
        waveInReset(device);
        for (int i = 0; i < BufferCount; i++) Collect(headers[(next + i) % BufferCount]);
        Close();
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
            Marshal.FreeHGlobal(header);
        }
        waveInClose(device);
        signal.Dispose();
    }
}
