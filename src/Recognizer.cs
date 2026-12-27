using System;
using System.Collections.Generic;
using System.IO;
using SherpaOnnx;

/// <summary>Turns speech into text with Parakeet v3 on this computer.</summary>
internal sealed class Recognizer
{
    private readonly object gate = new object();
    private OfflineRecognizer recognizer;

    /// <summary>Loads the model into memory if it isn't there yet.</summary>
    private void Prepare()
    {
        if (recognizer != null) return;
        var config = new OfflineRecognizerConfig();
        config.FeatConfig.SampleRate = Microphone.Rate;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.Transducer.Encoder = "encoder.int8.onnx";
        config.ModelConfig.Transducer.Decoder = "decoder.int8.onnx";
        config.ModelConfig.Transducer.Joiner = "joiner.int8.onnx";
        config.ModelConfig.Tokens = "tokens.txt";
        config.ModelConfig.ModelType = "nemo_transducer";
        config.ModelConfig.Provider = "cpu";
        config.ModelConfig.NumThreads = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
        config.DecodingMethod = "greedy_search";
        // Short names instead of full paths: special characters in the user name would confuse the library.
        Directory.SetCurrentDirectory(SpeechModel.Folder);
        recognizer = new OfflineRecognizer(config);
    }

    internal void Release()
    {
        lock (gate)
        {
            if (recognizer == null) return;
            recognizer.Dispose();
            recognizer = null;
        }
    }

    internal List<Word> Recognize(float[] audio)
    {
        lock (gate)
        {
            Prepare();
            using (OfflineStream stream = recognizer.CreateStream())
            {
                stream.AcceptWaveform(Microphone.Rate, audio);
                recognizer.Decode(stream);
                OfflineRecognizerResult result = stream.Result;
                return Words(result.Tokens, result.Timestamps, result.Durations);
            }
        }
    }

    /// <summary>Joins syllables into words. A new word starts with a space.</summary>
    private static List<Word> Words(string[] tokens, float[] times, float[] durations)
    {
        var words = new List<Word>();
        for (int i = 0; i < tokens.Length; i++)
        {
            string token = tokens[i].Replace('\u2581', ' ');
            float end = times[i] + (i < durations.Length ? durations[i] : 0.08f);
            if (words.Count == 0 || token.StartsWith(" "))
            {
                words.Add(new Word { Text = token.Trim(), Start = times[i], End = end });
                continue;
            }
            Word word = words[words.Count - 1];
            // The model often recognizes punctuation only in the pause. It doesn't make the word longer.
            if (token.Length > 0 && char.IsLetterOrDigit(token[0])) word.End = end;
            word.Text += token;
            words[words.Count - 1] = word;
        }
        words.RemoveAll(word => word.Core == "");
        return Punctuation.Convert(Numbers.Convert(words));
    }
}
