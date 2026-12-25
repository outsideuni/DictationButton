using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Web.Script.Serialization;

/// <summary>Alternative in the cloud. The key comes from the environment variable OPENAI_API_KEY.</summary>
internal static class OpenAi
{
    private static string Key
    {
        get
        {
            string value = Environment.GetEnvironmentVariable("OPENAI_API_KEY", EnvironmentVariableTarget.User);
            if (string.IsNullOrEmpty(value)) value = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            return (value ?? "").Trim();
        }
    }

    internal static bool IsReady { get { return Key != ""; } }

    internal static string Recognize(float[] audio)
    {
        using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(120) })
        using (var form = new MultipartFormDataContent())
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Key);
            form.Add(new StringContent("gpt-4o-transcribe"), "model");
            var file = new ByteArrayContent(Wav(audio));
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "dictation.wav");
            using (HttpResponseMessage response = client.PostAsync("https://api.openai.com/v1/audio/transcriptions", form).GetAwaiter().GetResult())
            {
                if (!response.IsSuccessStatusCode) throw new InvalidOperationException("OpenAI returned error " + (int)response.StatusCode + ".");
                string json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                object text;
                new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json).TryGetValue("text", out text);
                return ((text as string) ?? "").Trim();
            }
        }
    }

    private static byte[] Wav(float[] audio)
    {
        var memory = new MemoryStream();
        var writer = new BinaryWriter(memory);
        int bytes = audio.Length * 2;
        writer.Write("RIFF".ToCharArray());
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt ".ToCharArray());
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Microphone.Rate);
        writer.Write(Microphone.Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data".ToCharArray());
        writer.Write(bytes);
        foreach (float value in audio) writer.Write((short)Math.Max(-32768, Math.Min(32767, value * 32768)));
        return memory.ToArray();
    }
}
