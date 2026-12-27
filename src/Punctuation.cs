using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Turns spoken punctuation into marks: "Fragezeichen" and "question mark" become ?.</summary>
internal static class Punctuation
{
    private struct Mark
    {
        internal string Text;
        internal Sign Sign;
    }

    /// <summary>The spoken names in lower case, without spaces and hyphens. The recognition splits long names in different ways.</summary>
    private static readonly Dictionary<string, Mark> Marks = AllMarks();
    private const int LongestName = 4;

    /// <summary>Long names also count when the recognition misheard a letter or two.</summary>
    private static readonly Dictionary<string, int> Tolerance = new Dictionary<string, int>
    {
        { "ausrufezeichen", 2 }, { "anführungszeichen", 2 }, { "anführungsstriche", 2 }, { "gänsefüßchen", 2 },
        { "fragezeichen", 1 }, { "doppelpunkt", 1 }, { "semikolon", 1 }, { "gedankenstrich", 1 }, { "schrägstrich", 1 }
    };

    private static readonly string[] Beginnings =
    {
        "ausru", "anf", "führ", "frage", "gänse", "doppel", "semi", "klammer", "gedanken", "schräg", "strich", "zeichen", "exclam", "question", "quot"
    };

    /// <summary>Sometimes the recognition glues these names to the word before.</summary>
    private static readonly string[] Glued = { "ausrufezeichen", "ausrufungszeichen", "rufzeichen", "fragezeichen", "anführungszeichen", "anführungsstriche", "doppelpunkt", "semikolon" };

    /// <summary>
    /// After these words, someone talks about a mark: "ein Komma", "a question mark". Only articles that fit the noun count.
    /// "Was ist das Fragezeichen" and "What is that question mark" are questions.
    /// </summary>
    private static readonly HashSet<string> Articles = Set(
        "dem des ein einem eines kein keinem diesem dieses jedem jedes welchem meinem deinem seinem ihrem unserem am im zum vom beim pro "
        + "the a my your our every");
    private static readonly HashSet<string> MasculineArticles = Set(
        "der den einen keinen dieser diesen jeder jeden welcher welchen meinen deinen seinen ihren unseren");
    private static readonly HashSet<string> Adjectives = Set(
        "nächster nächsten erster ersten zweiter zweiten dritter dritten letzter letzten weiterer weiteren wichtiger wichtigen guter guten");
    private static readonly HashSet<string> Prepositions = Set("um zu bei unter ab von nach in an mit auf für seit gegen siehe bis");

    /// <summary>"Steig ein Ausrufezeichen": here, "ein" belongs to the verb. The second group needs something in between: "Schalte das Licht ein".</summary>
    private static readonly string[] VerbsWithEin = { "steig", "kauf", "schlaf", "schläf", "pack", "atme", "tret", "tritt", "logg", "check", "tauch" };
    private static readonly string[] VerbsWithObject =
    {
        "gib", "gebe", "geb", "füg", "trag", "stell", "schalt", "lad", "lädt", "hol", "bring", "lass", "lässt", "reich", "richt", "seh", "sieh",
        "fäll", "fiel", "fall", "nehm", "nimm", "stimm", "zahl", "lös", "räum", "misch", "blend"
    };

    /// <summary>"Anführungszeichen auf dem Tisch": here, "auf" belongs to the text.</summary>
    private static readonly HashSet<string> AfterPreposition = Set(
        "dem den der das die ein einem einen einer eine diesem diesen dieser mein meinem meinen meiner dein deinem deinen deiner hause haus viel wenig spät");

    private static HashSet<string> Set(string words)
    {
        return new HashSet<string>(words.Split(' '));
    }

    private static Dictionary<string, Mark> AllMarks()
    {
        var marks = new Dictionary<string, Mark>();
        Action<string, Sign, string> add = (text, sign, names) =>
        {
            foreach (string name in names.Split(' ')) marks[name] = new Mark { Text = text, Sign = sign };
        };
        add(".", Sign.None, "punkt punktzeichen fullstop");
        add(",", Sign.None, "komma kommazeichen beistrich comma");
        add(":", Sign.None, "doppelpunkt doppelpunktzeichen colon");
        add(";", Sign.None, "semikolon strichpunkt semicolon");
        add("?", Sign.None, "fragezeichen fragenzeichen questionmark");
        add("!", Sign.None, "ausrufezeichen ausrufungszeichen ausrufzeichen ausrufszeichen rufezeichen rufzeichen exclamationmark exclamationpoint exclamationsign");
        add("…", Sign.None, "auslassungspunkte auslassungszeichen ellipsis");
        add("–", Sign.Dash, "gedankenstrich emdash endash");
        add("-", Sign.Joint, "bindestrich hyphen");
        add("/", Sign.Joint, "schrägstrich slash forwardslash");
        add("'", Sign.Joint, "apostroph apostrophe");
        add("\"", Sign.Quote, "quotationmark quotationmarks invertedcommas");
        add("\"", Sign.Open, "openquote openquotes openingquote openingquotes openquotationmark openquotationmarks openingquotationmark openingquotationmarks beginquote startquote");
        add("\"", Sign.Close, "unquote closequote closequotes closingquote closingquotes closequotationmark closequotationmarks closingquotationmark closingquotationmarks endquote endquotes");
        foreach (string name in new[] { "anführungszeichen", "anführungsstriche", "anführungsstrich", "aufführungszeichen", "aufführungsstriche", "abführungszeichen",
            "abführungsstriche", "führungszeichen", "führungsstriche", "gänsefüßchen", "gänsefüsschen" })
        {
            add("\"", Sign.Quote, name);
            foreach (string end in new[] { "auf", "unten", "anfang", "beginn", "start", "öffnen" }) add("\"", Sign.Open, name + end);
            foreach (string end in new[] { "zu", "oben", "ende", "schluss", "schließen" }) add("\"", Sign.Close, name + end);
            add("\"", Sign.Open, "öffnende" + name);
            add("\"", Sign.Close, "schließende" + name);
        }
        foreach (string kind in new[] { "", "runde", "eckige" })
        {
            string name = kind + "klammer";
            add(kind == "eckige" ? "[" : "(", Sign.Open, name + "auf " + name + "offen " + name + "öffnen öffnende" + name);
            add(kind == "eckige" ? "]" : ")", Sign.Close, name + "zu " + name + "geschlossen " + name + "schließen schließende" + name);
        }
        foreach (string name in new[] { "parenthesis", "parentheses", "paren", "bracket", "brackets" })
        {
            add("(", Sign.Open, "open" + name + " opening" + name + " left" + name);
            add(")", Sign.Close, "close" + name + " closed" + name + " closing" + name + " right" + name);
        }
        return marks;
    }

    internal static string Convert(string text)
    {
        return Transcript.Join(Convert(text.Split(' ').Select(part => new Word { Text = part }).ToList()));
    }

    /// <summary>Replaces the spoken names. A mark stays a word of its own without letters, so it can follow later than the word before it.</summary>
    internal static List<Word> Convert(List<Word> words)
    {
        words = Separate(words);
        var result = new List<Word>();
        for (int i = 0; i < words.Count; i++)
        {
            int length;
            Mark mark;
            bool found = Find(words, i, out length, out mark);
            if (!found || IsMeant(words, i, length, mark))
            {
                Word word = words[i];
                if (found && length == 1 && mark.Sign == Sign.Quote) word.Sign = Sign.Perhaps;
                result.Add(word);
                continue;
            }
            Word last = words[i + length - 1];
            // The sentence can end with a closing quotation mark: He said "yes".
            bool ends = (mark.Sign == Sign.Quote || mark.Sign == Sign.Close) && last.EndsSentence;
            result.Add(new Word { Text = mark.Text + (ends ? last.Punctuation : ""), Sign = mark.Sign, Start = words[i].Start, End = last.End });
            i += length - 1;
        }
        return result;
    }

    // ---- Finding the names ----

    /// <summary>Looks for a name from this word on, the longest first: "Anführungszeichen auf" before "Anführungszeichen".</summary>
    private static bool Find(List<Word> words, int i, out int length, out Mark mark)
    {
        mark = new Mark();
        int most = 1;
        while (most < LongestName && i + most < words.Count && IsOneName(words, i + most)) most++;
        for (length = most; length > 0; length--)
        {
            string name = string.Concat(Enumerable.Range(i, length).Select(at => Corrected(Compact(words, at))));
            if (!Marks.TryGetValue(name, out mark) && !(length == 2 && name.EndsWith("zeichen") && Marks.TryGetValue(Corrected(name), out mark) && IsHalf(words, i))) continue;
            string end = Key(words, i + length - 1);
            bool preposition = length > 1 && mark.Text == "\"" && (end == "auf" || end == "zu");
            if (preposition && words[i + length - 1].Punctuation == "" && AfterPreposition.Contains(Key(words, i + length))) continue;
            return true;
        }
        length = 1;
        string word = Key(words, i);
        // "Period" is also a span of time. As a mark, it stands alone after the sentence.
        if (word == "period" && i > 0 && words[i - 1].EndsSentence && (words[i].EndsSentence || i + 1 == words.Count))
        {
            mark = Marks["punkt"];
            return true;
        }
        if (word == "quote" && !Articles.Contains(Key(words, i - 1)) && Enumerable.Range(i + 1, Math.Min(25, words.Count - i - 1)).Any(at =>
            Key(words, at) == "unquote" || Key(words, at) == "quote" && (Key(words, at - 1) == "end" || Key(words, at - 1) == "close")) && Key(words, i + 1) != "unquote")
        {
            mark = Marks["openquote"];
            return true;
        }
        return false;
    }

    /// <summary>The word can continue the name before it. In long names, the recognition even sets commas: "Ausrufe, Zeichen".</summary>
    private static bool IsOneName(List<Word> words, int i)
    {
        string between = words[i - 1].Punctuation;
        if (between == "") return true;
        string before = Key(words, i - 1);
        string word = Key(words, i);
        bool second = word == "zeichen" || word == "strich" || word == "striche";
        if (second && (before.StartsWith("ausruf") || before.StartsWith("anführ"))) return true;
        return between == "," && (word == "zeichen" || before == "doppel" && word == "punkt");
    }

    /// <summary>"Ausrufen Zeichen" is a misheard name, "so Ausrufezeichen" is a word and a name.</summary>
    private static bool IsHalf(List<Word> words, int i)
    {
        return Key(words, i + 1) == "zeichen" && Key(words, i).Length >= 6;
    }

    /// <summary>The name that was probably said, or the word itself.</summary>
    private static string Corrected(string word)
    {
        if (word.Length < 8 || Marks.ContainsKey(word)) return word;
        foreach (KeyValuePair<string, int> name in Tolerance)
        {
            // "Doppelpunkte" and "des Ausrufezeichens" are words.
            if (word == name.Key + "e" || word == name.Key + "s" || word == name.Key + "en" || word == name.Key + "es") return word;
            if (Distance(word, name.Key) <= name.Value) return name.Key;
        }
        // No other word starts like this: "Anführungszeit", "Ausrufezeit".
        if (word.Length > 11 && word.StartsWith("anführungs")) return "anführungszeichen";
        if (word.StartsWith("ausrufezei")) return "ausrufezeichen";
        return word;
    }

    /// <summary>How many letters are different, missing or too many.</summary>
    private static int Distance(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 2) return 3;
        int[] row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int change = diagonal + (a[i - 1] == b[j - 1] ? 0 : 1);
                diagonal = row[j];
                row[j] = Math.Min(change, Math.Min(row[j], row[j - 1]) + 1);
            }
        }
        return row[b.Length];
    }

    /// <summary>Splits "Neinausrufezeichen", "Nein,Ausrufezeichen" and "Müller-Schrägstrich-Meier".</summary>
    private static List<Word> Separate(List<Word> words)
    {
        var result = new List<Word>();
        for (int i = 0; i < words.Count; i++)
        {
            Word word = words[i];
            string core = word.Core.ToLowerInvariant();
            int slash = core.IndexOf("-schrägstrich", StringComparison.Ordinal);
            int after = slash + "-schrägstrich".Length;
            if (slash > 0 && (after == core.Length || core[after] == '-'))
            {
                result.Add(Part(word, 0, slash));
                result.Add(Part(word, slash + 1, after));
                if (after + 1 < core.Length) result.Add(Part(word, after + 1, word.Text.Length));
                continue;
            }
            // Said several times in a row, the recognition shortens "Nein Ausrufezeichen" to "Nein,zeichen".
            if (core.EndsWith(",zeichen") && core.Length > 9)
            {
                Word mark = Part(word, core.Length - 7, word.Text.Length);
                mark.Text = "Ausrufezeichen";
                result.Add(Part(word, 0, core.Length - 8));
                result.Add(mark);
                continue;
            }
            string name = Glued.FirstOrDefault(core.EndsWith);
            int cut = name == null ? 0 : core.Length - name.Length;
            string rest = core.Substring(0, cut).TrimEnd('-', ',', '.');
            // "ein Riesenfragezeichen"
            bool meant = IsArticle(Key(words, i - 1), true);
            if (rest.Length < 2 || meant || Marks.ContainsKey(core.Replace("-", "")) || Corrected(core) != core)
            {
                result.Add(word);
                continue;
            }
            result.Add(Part(word, 0, rest.Length));
            result.Add(Part(word, cut, word.Text.Length));
        }
        return result;
    }

    private static Word Part(Word word, int from, int to)
    {
        float letter = (word.End - word.Start) / word.Text.Length;
        return new Word { Text = word.Text.Substring(from, to - from), Start = word.Start + from * letter, End = word.Start + to * letter };
    }

    /// <summary>"Ausruhen" or "Anführen" can still turn into the name of a mark, so it is too early to fix the text there.</summary>
    internal static bool MayBecomeMark(Word word)
    {
        string core = word.Core.ToLowerInvariant();
        return Beginnings.Any(core.StartsWith);
    }

    // ---- Words that are meant as words ----

    /// <summary>The word itself is meant: "ein wichtiger Punkt", "Punkt 3 der Liste".</summary>
    private static bool IsMeant(List<Word> words, int i, int length, Mark mark)
    {
        bool connected = i > 0 && words[i - 1].Punctuation == "";
        string before = connected ? Key(words, i - 1) : "";
        string name = Key(words, i);
        if (mark.Sign == Sign.Open || mark.Sign == Sign.Close) return false;
        if (mark.Sign == Sign.Quote)
        {
            if (before == "in" || before == "ohne" || before == "without") return true;
            // "ein Anführungszeichen Experte Anführungszeichen" needs the second one.
            return (IsArticle(before, true) || before == "die" || before == "keine") && !HasPartner(words, i + length);
        }
        bool masculine = name.EndsWith("punkt") || name.EndsWith("strich");
        if (IsArticle(before, masculine) && !(before == "ein" && EndsVerb(words, i, length)) && !(before == "am" && Key(words, i - 2) == "i")) return true;
        if (before == "an" && (name.StartsWith("exclamation") || name == "ellipsis" || name == "apostrophe")) return true;
        // "Das Fragezeichen fehlt"
        if (before == "das" && words[i - 1].Text[0] == 'D' && words[i + length - 1].Punctuation == "" && i + length < words.Count) return true;
        bool question = mark.Text == "?";
        if (!question && mark.Sign == Sign.None && (before == "oder" || before == "or")) return true;
        // "ohne Punkt und Komma"
        if (name == "punkt" && Key(words, i + 1) == "und" && Key(words, i + 2) == "komma") return true;
        if (name == "komma" && before == "und" && Key(words, i - 2) == "punkt") return true;
        if (name != "punkt") return false;
        if (Adjectives.Contains(before)) return true;
        bool adjective = before != "" && char.IsLower(words[i - 1].Text[0]) && new[] { "e", "er", "en", "em", "es" }.Any(before.EndsWith);
        if (adjective && i > 1 && words[i - 2].Punctuation == "" && IsArticle(Key(words, i - 2), true)) return true;
        // "Punkt für Punkt"
        if (before == "für" && Key(words, i - 2) == "punkt" || Key(words, i + 1) == "für" && Key(words, i + 2) == "punkt") return true;
        bool number = i + 1 < words.Count && words[i].Punctuation == "" && char.IsDigit(words[i + 1].Text[0]);
        return number && (before == "" || Prepositions.Contains(before));
    }

    private static bool HasPartner(List<Word> words, int from)
    {
        for (int i = from; i < words.Count && i < from + 15; i++)
        {
            int length;
            Mark mark;
            if (Find(words, i, out length, out mark) && mark.Text == "\"") return true;
        }
        return false;
    }

    /// <summary>"Kauf bitte ein Ausrufezeichen" is a request, "Mir fällt ein Punkt ein" is about a point.</summary>
    private static bool EndsVerb(List<Word> words, int i, int length)
    {
        string after = Key(words, i + length);
        if (words[i + length - 1].Punctuation == "" && (after == "ein" || after == "vor")) return false;
        for (int at = i - 2; at >= 0 && at > i - 9 && words[at].Punctuation == ""; at--)
        {
            string word = Key(words, at);
            if (VerbsWithEin.Any(word.StartsWith) || at < i - 2 && VerbsWithObject.Any(word.StartsWith)) return true;
        }
        return false;
    }

    private static bool IsArticle(string word, bool masculine)
    {
        return Articles.Contains(word) || masculine && MasculineArticles.Contains(word);
    }

    private static string Key(List<Word> words, int i)
    {
        return i < 0 || i >= words.Count ? "" : words[i].Core.ToLowerInvariant();
    }

    private static string Compact(List<Word> words, int i)
    {
        return Key(words, i).Replace("-", "");
    }
}
