using System;

/// <summary>
/// Tells speech from silence, so the recognition can rest while nobody speaks. It works with the volume only.
/// Nothing gets lost: the audio is kept, and even in silence it is recognized now and then.
/// </summary>
internal sealed class Ear
{
    /// <summary>After the last sound, the recognition goes on for a while to finish the sentence.</summary>
    private const float FinishFor = 3;
    /// <summary>The longer the silence, the longer the rest, up to this many seconds.</summary>
    private const float LongestRest = 5;
    private const float Quietest = 0.0008f;
    /// <summary>Speech is at least this much louder than the background.</summary>
    private const float Contrast = 2.5f;

    private float background = 1;
    private float sinceSound;
    private float sinceCheck;

    /// <summary>Whether the recognition should run now.</summary>
    internal bool Hears(float[] samples)
    {
        const int step = Microphone.Rate / 20;
        for (int from = 0; from + step <= samples.Length; from += step)
        {
            double sum = 0;
            for (int i = from; i < from + step; i++) sum += samples[i] * samples[i];
            float volume = (float)Math.Sqrt(sum / step);
            // The background follows quickly when it gets quieter and slowly when it gets louder.
            background = Math.Max(Quietest, volume < background ? volume : background * 1.002f);
            if (volume > background * Contrast) sinceSound = 0;
        }
        float length = samples.Length / (float)Microphone.Rate;
        sinceSound += length;
        sinceCheck += length;
        if (sinceSound > FinishFor && sinceCheck < Math.Min(sinceSound, LongestRest)) return false;
        sinceCheck = 0;
        return true;
    }
}
