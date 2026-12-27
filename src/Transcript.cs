using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

/// <summary>A recognized word with its place in the audio, in seconds.</summary>
internal struct Word
{
    private static readonly char[] Marks = { '.', ',', '!', '?', ';', ':' };

    internal string Text;
    internal float Start;
    internal float End;

    /// <summary>Spoken punctuation. It follows the word before it without a gap.</summary>
    internal bool IsMark { get { return Text != "" && Core == ""; } }
    internal string Core { get { return Text.TrimEnd(Marks); } }
    internal string Punctuation { get { return Text.Substring(Core.Length); } }
    internal bool EndsSentence { get { return Punctuation.IndexOfAny(new[] { '.', '!', '?' }) >= 0; } }

    internal bool Matches(Word other)
    {
        return string.Equals(Core, other.Core, StringComparison.CurrentCultureIgnoreCase);
    }
}

/// <summary>
/// Turns speech recognition into live dictation. The running audio is recognized again several times per second.
/// Assumed words appear right away and change when the rest of the sentence suggests something else.
/// Older sentences become fixed, which keeps the audio short and every pass fast.
/// </summary>
internal sealed class Transcript
{
    private const float CutSentenceAfter = 6;
    private const float CutAnywhereAfter = 12;
    private const float Silence = 2;
    /// <summary>From even shorter audio, the recognition only guesses sounds like "Uh".</summary>
    private const float FirstWordAfter = 0.6f;
    /// <summary>This many words at the end may change right away. Further ahead, it takes two equal passes.</summary>
    private const int LooseWords = 3;
    /// <summary>After this much silence, the punctuation appears too. Otherwise you would type it yourself and have it twice.</summary>
    private const float PunctuationAfter = 0.8f;

    private readonly List<float> audio = new List<float>();
    private string fixedText = "";
    private Word? lastFixed;
    /// <summary>What goes between the fixed text and the next word. null means: punctuation and a space.</summary>
    private string joint;
    /// <summary>What follows at the very end if no other word is added.</summary>
    private string ending;
    private string lastText = "";
    private bool punctuationShown;
    private List<Word> shown = new List<Word>();
    private List<Word> previous = new List<Word>();
    private int postponed;

    /// <summary>Takes new audio and returns everything that should be recognized now.</summary>
    internal float[] Add(float[] samples)
    {
        audio.AddRange(samples);
        return audio.ToArray();
    }

    /// <summary>Processes one pass of the recognition and returns the whole text of the dictation.</summary>
    /// <param name="words">The words for the audio from <see cref="Add"/>.</param>
    /// <param name="end">The recording is over.</param>
    internal string Update(List<Word> words, bool end)
    {
        if (!end && fixedText == "" && shown.Count == 0 && audio.Count < FirstWordAfter * Microphone.Rate) return "";
        int known = CountFixed(words);
        // The times shift a little with every pass. The connection moves along.
        if (known > 0) lastFixed = words[known - 1];
        List<Word> rest = words.GetRange(known, words.Count - known);
        List<Word> before = previous;
        previous = rest;

        if (!end && postponed < 2 && IsUncertain(rest, before))
        {
            postponed++;
            return lastText = Compose(shown, false);
        }
        postponed = 0;
        shown = rest;
        lastText = Compose(rest, end);
        if (!end) Shorten(before);
        return lastText;
    }

    /// <summary>Fixes everything shown so far and returns it. After that, words are only added.</summary>
    internal string Hold()
    {
        fixedText = lastText;
        if (shown.Count > 0)
        {
            lastFixed = shown[shown.Count - 1];
            joint = ending = null;
        }
        if (punctuationShown) joint = ending = " ";
        punctuationShown = false;
        shown = new List<Word>();
        previous = new List<Word>();
        return fixedText;
    }

    /// <summary>
    /// You typed something yourself or moved the cursor. The punctuation of the last sentence would now end up in the wrong place,
    /// for example at the start of the next message.
    /// </summary>
    /// <param name="gap">What is missing before the next word: a space or nothing.</param>
    internal void HandOver(string gap)
    {
        joint = gap;
        ending = "";
    }

    /// <summary>The punctuation after the last word appears when the next word follows or there is a pause.</summary>
    private string Compose(List<Word> words, bool end)
    {
        var text = new StringBuilder(fixedText);
        string punctuation = lastFixed.HasValue ? lastFixed.Value.Punctuation : "";
        bool spoken = lastFixed.HasValue && lastFixed.Value.IsMark;
        for (int i = 0; i < words.Count; i++)
        {
            Word word = words[i];
            bool joined = i == 0 && joint != null;
            if (word.IsMark)
            {
                // A spoken mark replaces the one that the recognition assumed, unless that can't change anymore.
                if (joined) punctuation = EndsWithMark(text) ? "" : word.Text;
                else punctuation = spoken ? punctuation + word.Text : word.Text;
                spoken = true;
                continue;
            }
            if (joined) text.Append(joint);
            else if (text.Length > 0 || spoken) text.Append(punctuation).Append(' ');
            text.Append(word.Core);
            punctuation = word.Punctuation;
            spoken = false;
        }
        punctuationShown = false;
        if (end && words.Count == 0 && ending != null)
        {
            text.Append(ending);
        }
        else if (end && (text.Length > 0 || spoken))
        {
            text.Append(punctuation).Append(' ');
        }
        else if (punctuation != "" && (words.Count > 0 || joint == null) && (spoken || text.Length > 0 && IsPause(words)))
        {
            text.Append(punctuation);
            punctuationShown = true;
        }
        return text.ToString();
    }

    private static bool EndsWithMark(StringBuilder text)
    {
        return text.Length > 0 && ".,!?;:".IndexOf(text[text.Length - 1]) >= 0;
    }

    private bool IsPause(List<Word> words)
    {
        float last = words.Count > 0 ? words[words.Count - 1].End : lastFixed.HasValue ? lastFixed.Value.End : 0;
        return audio.Count / (float)Microphone.Rate - last >= PunctuationAfter;
    }

    /// <summary>If something further ahead changes in one pass only, the text would just flicker.</summary>
    private bool IsUncertain(List<Word> current, List<Word> before)
    {
        int same = 0;
        while (same < current.Count && same < shown.Count && current[same].Text == shown[same].Text) same++;
        if (same >= shown.Count - LooseWords) return false;
        return same >= current.Count || same >= before.Count || current[same].Text != before[same].Text;
    }

    /// <summary>Counts how many words from the start are already fixed.</summary>
    private int CountFixed(List<Word> words)
    {
        if (!lastFixed.HasValue) return 0;
        Word last = lastFixed.Value;
        int match = -1;
        float distance = 0.5f;
        for (int i = 0; i < words.Count; i++)
        {
            float away = Math.Abs(words[i].Start - last.Start);
            if (away >= distance || !words[i].Matches(last)) continue;
            distance = away;
            match = i;
        }
        if (match >= 0) return match + 1;
        // The word sounds different by now. Then the time decides.
        return words.TakeWhile(word => (word.Start + word.End) / 2 <= last.End).Count();
    }

    /// <summary>Fixes finished sentences and drops their audio, so every pass stays fast.</summary>
    private void Shorten(List<Word> before)
    {
        float length = audio.Count / (float)Microphone.Rate;
        float lastEnd = shown.Count > 0 ? shown[shown.Count - 1].End : lastFixed.HasValue ? lastFixed.Value.End : 0;
        if (length - lastEnd > Silence)
        {
            // In a pause, only as much silence stays as the recognition needs for the end of the sentence.
            int from = lastEnd > 0 ? Samples(lastEnd + 1) : 0;
            audio.RemoveRange(from, Math.Max(0, audio.Count - Microphone.Rate / 2 - from));
        }
        if (length < CutSentenceAfter) return;

        // Everything up to and including the first word after the cut becomes fixed. The next pass continues from there.
        int cut = -1;
        float widest = -1;
        bool atSentence = false;
        for (int i = 0; i < shown.Count && i < before.Count && shown[i].Text == before[i].Text; i++)
        {
            if (shown[i].End > length - 1) break;
            Word? ahead = i > 0 ? shown[i - 1] : lastFixed;
            if (!ahead.HasValue || shown[i].IsMark) continue;
            float pause = shown[i].Start - ahead.Value.End;
            if (ahead.Value.EndsSentence)
            {
                atSentence = true;
                cut = i;
            }
            else if (!atSentence && length > CutAnywhereAfter && shown[i].Start > length / 3 && pause > widest)
            {
                widest = pause;
                cut = i;
            }
        }
        if (cut < 0) return;

        Word anchor = shown[cut];
        float endBefore = cut > 0 ? shown[cut - 1].End : lastFixed.Value.End;
        int samples = Samples(Math.Max((endBefore + anchor.Start) / 2, anchor.Start - 0.3f));
        float offset = samples / (float)Microphone.Rate;
        bool wasShown = punctuationShown;
        fixedText = TextUpTo(cut);
        punctuationShown = wasShown;
        joint = ending = null;
        lastFixed = Shifted(anchor, offset);
        shown = shown.Skip(cut + 1).Select(word => Shifted(word, offset)).ToList();
        previous = shown;
        audio.RemoveRange(0, samples);
    }

    /// <summary>The text up to and including this word, without its punctuation.</summary>
    private string TextUpTo(int index)
    {
        Word word = shown[index];
        List<Word> words = shown.GetRange(0, index);
        words.Add(new Word { Text = word.Core, Start = word.Start, End = word.End });
        return Compose(words, false);
    }

    private static Word Shifted(Word word, float offset)
    {
        return new Word { Text = word.Text, Start = word.Start - offset, End = word.End - offset };
    }

    private int Samples(float seconds)
    {
        return Math.Max(0, Math.Min(audio.Count, (int)(seconds * Microphone.Rate)));
    }
}
