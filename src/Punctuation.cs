using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Turns spoken punctuation into marks: "Fragezeichen" and "question mark" become ?.</summary>
internal static class Punctuation
{
    private static readonly Dictionary<string, string> Marks = new Dictionary<string, string>
    {
        { "punkt", "." }, { "komma", "," }, { "doppelpunkt", ":" }, { "fragezeichen", "?" }, { "ausrufezeichen", "!" }, { "ausrufungszeichen", "!" },
        { "semikolon", ";" }, { "strichpunkt", ";" }, { "comma", "," }, { "colon", ":" }, { "semicolon", ";" },
        { "doppel punkt", ":" }, { "frage zeichen", "?" }, { "ausrufe zeichen", "!" }, { "strich punkt", ";" },
        { "question mark", "?" }, { "exclamation mark", "!" }, { "exclamation point", "!" }, { "full stop", "." }
    };

    /// <summary>
    /// After these words, someone talks about a mark: "ein Komma", "a question mark". Only articles that fit the noun count.
    /// "Was ist das Fragezeichen" and "What is that question mark" are questions.
    /// </summary>
    private static readonly HashSet<string> Articles = Set(
        "dem des ein einem eines kein keinem diesem dieses jedem jedes welchem meinem deinem seinem ihrem unserem am im zum vom beim pro "
        + "the a an my your his our their no each every");
    private static readonly HashSet<string> MasculineArticles = Set(
        "der den einen keinen dieser diesen jeder jeden welcher welchen meinen deinen seinen ihren unseren");
    private static readonly HashSet<string> Adjectives = Set(
        "nächster nächsten erster ersten zweiter zweiten dritter dritten letzter letzten weiterer weiteren wichtiger wichtigen guter guten");
    private static readonly HashSet<string> Prepositions = Set("um zu bei unter ab von nach in an mit auf für seit gegen siehe bis");

    private static HashSet<string> Set(string words)
    {
        return new HashSet<string>(words.Split(' '));
    }

    internal static string Convert(string text)
    {
        string result = "";
        bool spoken = false;
        foreach (Word word in Convert(text.Split(' ').Select(part => new Word { Text = part }).ToList()))
        {
            if (word.IsMark) result = (spoken ? result : result.TrimEnd('.', ',', '!', '?', ';', ':')) + word.Text;
            else result += (result == "" ? "" : " ") + word.Text;
            spoken = word.IsMark;
        }
        return result;
    }

    /// <summary>Replaces the spoken names. A mark stays a word of its own without letters, so it can follow later than the word before it.</summary>
    internal static List<Word> Convert(List<Word> words)
    {
        var result = new List<Word>();
        bool sentence = false;
        for (int i = 0; i < words.Count; i++)
        {
            Word word = words[i];
            int length = 1;
            string mark;
            bool found = Marks.TryGetValue(Key(words, i), out mark);
            if (!found && i + 1 < words.Count && word.Punctuation == "")
            {
                found = Marks.TryGetValue(Key(words, i) + " " + Key(words, i + 1), out mark);
                length = 2;
            }
            if (found && !IsMeant(words, i, length))
            {
                i += length - 1;
                result.Add(new Word { Text = mark, Start = word.Start, End = words[i].End });
                sentence = mark == "." || mark == "?" || mark == "!";
                continue;
            }
            if (sentence) word.Text = char.ToUpper(word.Text[0]) + word.Text.Substring(1);
            sentence = false;
            result.Add(word);
        }
        return result;
    }

    /// <summary>The word itself is meant: "ein wichtiger Punkt", "Punkt 3 der Liste".</summary>
    private static bool IsMeant(List<Word> words, int i, int length)
    {
        bool connected = i > 0 && words[i - 1].Punctuation == "";
        string before = connected ? Key(words, i - 1) : "";
        bool masculine = Key(words, i).EndsWith("punkt");
        if (IsArticle(before, masculine)) return true;
        bool question = Key(words, i) == "fragezeichen" || Key(words, i) == "question";
        if (!question && (before == "oder" || before == "or")) return true;
        if (Key(words, i) != "punkt") return false;
        if (Adjectives.Contains(before)) return true;
        bool adjective = before != "" && char.IsLower(words[i - 1].Text[0]) && new[] { "e", "er", "en", "em", "es" }.Any(before.EndsWith);
        if (adjective && i > 1 && words[i - 2].Punctuation == "" && IsArticle(Key(words, i - 2), true)) return true;
        // "Punkt für Punkt"
        if (before == "für" && Key(words, i - 2) == "punkt" || Key(words, i + 1) == "für" && Key(words, i + 2) == "punkt") return true;
        bool number = i + 1 < words.Count && words[i].Punctuation == "" && char.IsDigit(words[i + 1].Text[0]);
        return number && (before == "" || Prepositions.Contains(before));
    }

    private static bool IsArticle(string word, bool masculine)
    {
        return Articles.Contains(word) || masculine && MasculineArticles.Contains(word);
    }

    private static string Key(List<Word> words, int i)
    {
        return i < 0 || i >= words.Count ? "" : words[i].Core.ToLowerInvariant();
    }
}
