using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>Writes spoken German and English numbers as digits: "fünfundzwanzig" and "twenty-five" become 25.</summary>
internal static class Numbers
{
    private const long None = -1;

    private static readonly Dictionary<string, long> German = new Dictionary<string, long>
    {
        { "null", 0 }, { "eins", 1 }, { "zwei", 2 }, { "zwo", 2 }, { "drei", 3 }, { "vier", 4 }, { "fünf", 5 }, { "sechs", 6 },
        { "sieben", 7 }, { "acht", 8 }, { "neun", 9 }, { "zehn", 10 }, { "elf", 11 }, { "zwölf", 12 }, { "dreizehn", 13 },
        { "vierzehn", 14 }, { "fünfzehn", 15 }, { "sechzehn", 16 }, { "siebzehn", 17 }, { "achtzehn", 18 }, { "neunzehn", 19 },
        { "zwanzig", 20 }, { "dreißig", 30 }, { "dreissig", 30 }, { "vierzig", 40 }, { "fünfzig", 50 }, { "sechzig", 60 },
        { "siebzig", 70 }, { "achtzig", 80 }, { "neunzig", 90 }
    };

    private static readonly Dictionary<string, long> English = new Dictionary<string, long>
    {
        { "zero", 0 }, { "one", 1 }, { "two", 2 }, { "three", 3 }, { "four", 4 }, { "five", 5 }, { "six", 6 }, { "seven", 7 },
        { "eight", 8 }, { "nine", 9 }, { "ten", 10 }, { "eleven", 11 }, { "twelve", 12 }, { "thirteen", 13 }, { "fourteen", 14 },
        { "fifteen", 15 }, { "sixteen", 16 }, { "seventeen", 17 }, { "eighteen", 18 }, { "nineteen", 19 }, { "twenty", 20 },
        { "thirty", 30 }, { "forty", 40 }, { "fifty", 50 }, { "sixty", 60 }, { "seventy", 70 }, { "eighty", 80 }, { "ninety", 90 }
    };

    private static readonly HashSet<string> Months = Set("januar jänner februar märz april mai juni juli august september oktober november dezember");
    private static readonly HashSet<string> Large = Set("million millionen milliarde milliarden billion billionen billiarde billiarden trillion");
    private static readonly HashSet<string> Points = Set("komma comma punkt point dot");
    /// <summary>Before these words, "ein" is a number and not an article.</summary>
    private static readonly HashSet<string> Units = Set("prozent percent euro cent dollar uhr gigabyte megabyte kilobyte terabyte pixel");
    /// <summary>After these words, "one" is a number and not a pronoun.</summary>
    private static readonly HashSet<string> Counted = Set("number version step page chapter option phase part level line port room channel slide figure table");
    private static readonly HashSet<string> EnglishWords = Set("is a the not or and to was if return returns value pointer are it be be can with for");
    /// <summary>Letters of other languages, whose words can look like numbers. In Polish, "ten" means "this".</summary>
    private const string ForeignLetters = "ąćęłńśźżčšřžěýůťďňőűășțģķļņėįųāēī";

    private static HashSet<string> Set(string words)
    {
        return new HashSet<string>(words.Split(' '));
    }

    internal static string Convert(string text)
    {
        return string.Join(" ", Convert(text.Split(' ').Select(word => new Word { Text = word }).ToList()).Select(word => word.Text));
    }

    /// <summary>Joins the words of every number into one word with digits.</summary>
    internal static List<Word> Convert(List<Word> words)
    {
        if (words.Any(word => word.Text.ToLowerInvariant().IndexOfAny(ForeignLetters.ToCharArray()) >= 0)) return words;
        var result = new List<Word>();
        for (int i = 0; i < words.Count;)
        {
            int next = i;
            string digits = IsException(words, i) ? null : Date(words, ref next) ?? Number(words, ref next);
            if (digits == null)
            {
                result.Add(words[i++]);
                continue;
            }
            Word last = words[next - 1];
            result.Add(new Word { Text = digits + last.Punctuation, Start = words[i].Start, End = last.End });
            i = next;
        }
        return result;
    }

    // ---- Words that only look like numbers ----

    private static bool IsException(List<Word> words, int i)
    {
        string word = Key(words, i);
        string before = Key(words, i - 1);
        string after = Key(words, i + 1);
        if (word == "acht")
            return before == "außer" || before == "gib" || before == "gebt" || before == "nimm" || words[i].Core == "Acht" && before == "in"
                || after == "geben" || after == "gegeben" || after == "zu" && Key(words, i + 2) == "geben" || after == "nehmen" || after == "genommen";
        if (word == "tausend") return after == "dank";
        if (word == "null") return EnglishWords.Contains(before) || EnglishWords.Contains(after);
        if (word == "one")
            return !(Counted.Contains(before) || Units.Contains(after) || Large.Contains(after) || after == "hundred" || after == "thousand"
                || Points.Contains(after) && Value(words, i + 2) != None || Value(words, i - 1) != None || Value(words, i + 1) != None);
        return false;
    }

    // ---- Numbers ----

    /// <summary>Reads a number from this place on, with decimals and versions like 1.4.0.</summary>
    private static string Number(List<Word> words, ref int next)
    {
        int start = next;
        string half = Half(Key(words, next));
        if (half != null)
        {
            next++;
            return half;
        }
        int at = next;
        long value = Integer(words, ref at);
        if (value == None) return null;

        // Eine Million zweihunderttausend
        if (Continues(words, at) && Large.Contains(Key(words, at)) && Key(words, at).StartsWith("million") && Continues(words, at + 1))
        {
            int rest = at + 1;
            long small = Integer(words, ref rest);
            if (small != None && small > 0 && small < 1000000 && value < 1000 && !(rest < words.Count && Large.Contains(Key(words, rest))))
            {
                next = rest;
                return Text(value * 1000000 + small);
            }
        }
        string text = at == start + 1 && IsDigits(words[start].Core) ? words[start].Core : Text(value);
        bool spoken = at > start + 1 || !IsDigits(words[start].Core);

        while (Continues(words, at) && Points.Contains(Key(words, at)) && Continues(words, at + 1))
        {
            int after = at + 1;
            string decimals = Decimals(words, ref after);
            if (decimals == null) break;
            string point = Key(words, at);
            bool comma = point == "komma" || point == "comma";
            // "eins Komma zwei Komma drei" is a list.
            if (comma && Continues(words, start) && Points.Contains(Key(words, start - 1)) && Value(words, start - 2) != None) break;
            if (comma && Continues(words, after) && Points.Contains(Key(words, after)) && Value(words, after + 1) != None) break;
            // After a spoken full stop, the next sentence starts with a capital letter.
            if (point == "punkt" && char.IsUpper(words[at + 1].Text[0])) break;
            text += (comma ? "," : ".") + decimals;
            at = after;
            spoken = true;
        }
        if (Continues(words, at) && Key(words, at) == "and" && Key(words, at + 1) == "a" && Key(words, at + 2) == "half" && IsDigits(text))
        {
            text += ".5";
            at += 3;
            spoken = true;
        }
        if (!spoken) return null;
        next = at;
        return text;
    }

    /// <summary>After the point, single digits belong together: "drei Komma eins vier" is 3,14.</summary>
    private static string Decimals(List<Word> words, ref int next)
    {
        string text = "";
        while (next < words.Count)
        {
            long value = Value(words, next);
            bool digits = IsDigits(words[next].Core);
            if (value == None || text != "" && (value > 9 || digits)) break;
            if (value > 9 && !digits)
            {
                value = Integer(words, ref next);
                return value > 999 ? null : Text(value);
            }
            text += digits ? words[next].Core : Text(value);
            next++;
            if (digits || !Continues(words, next)) break;
        }
        return text == "" ? null : text;
    }

    /// <summary>Reads a whole number that can consist of several words: "two hundred and five".</summary>
    private static long Integer(List<Word> words, ref int next)
    {
        int at = next;
        long value = Article(words, at) ? 1 : Value(words, at);
        if (value == None)
        {
            if (Scale(Key(words, at)) == 0) return None;
            value = Scale(Key(words, at));
        }
        long total = 0;
        at++;
        while (Continues(words, at))
        {
            string key = Key(words, at);
            long scale = Scale(key);
            if (scale == 100 && value > 0 && value < 100)
            {
                value *= 100;
                at++;
                continue;
            }
            if (scale == 1000 && total == 0 && value > 0 && value < 1000)
            {
                total = value * 1000;
                value = 0;
                at++;
                continue;
            }
            int number = at;
            bool joined = key == "and" || key == "und";
            if (joined)
            {
                if (!Continues(words, at + 1)) break;
                number++;
            }
            long more = Value(words, number);
            long following = Continues(words, number + 1) ? Scale(Key(words, number + 1)) : 0;
            if (more == None || IsDigits(words[number].Core)) break;
            bool english = English.ContainsKey(Key(words, number));
            // drei und zwanzig
            if (key == "und" && value > 0 && value < 10 && more >= 20 && more < 100 && more % 10 == 0 && !english)
            {
                value += more;
                at = number + 1;
                continue;
            }
            bool afterThousand = value == 0 && total > 0 || value >= 1000 && value % 1000 == 0;
            bool fits = more > 0 && (afterThousand ? more < 1000 && !(joined && more > 99)
                : value >= 100 && value % 100 == 0 ? more < 100 && following == 0
                : !joined && english && value % 100 >= 20 && value % 10 == 0 && more < 10);
            if (!fits || joined && following != 0) break;
            value += more;
            at = number + 1;
        }
        value += total;

        // nineteen eighty-four, twenty twenty-six
        if (value >= 16 && value <= 20 && at == next + 1 && English.ContainsKey(Key(words, next)) && Continues(words, at)
            && Value(words, at) >= 10 && Value(words, at) < 100 && !IsDigits(words[at].Core))
        {
            int end = at;
            long rest = Integer(words, ref end);
            if (rest >= 10 && rest < 100 && !(Continues(words, end) && Units.Contains(Key(words, end))))
            {
                value = value * 100 + rest;
                at = end;
            }
        }
        next = at;
        return value;
    }

    /// <summary>"ein" and "a" count only where the number 1 is meant.</summary>
    private static bool Article(List<Word> words, int i)
    {
        string word = Key(words, i);
        if (!Continues(words, i + 1)) return false;
        string after = Key(words, i + 1);
        if (word == "a") return Scale(after) > 0 || after == "million" || after == "billion";
        if (word != "ein" && word != "eine" && word != "einer" && word != "einen" && word != "einem") return false;
        if (Large.Contains(after)) return true;
        return word == "ein" && (Scale(after) > 0 || Units.Contains(after) || after == "komma" && Value(words, i + 2) != None);
    }

    private static long Scale(string word)
    {
        return word == "hundert" || word == "hundred" ? 100 : word == "tausend" || word == "thousand" ? 1000 : 0;
    }

    /// <summary>The value of a single word, or None.</summary>
    private static long Value(List<Word> words, int i)
    {
        string word = Key(words, i);
        if (word == "") return None;
        long value;
        if (IsDigits(word)) return word.Length <= 9 ? long.Parse(word, CultureInfo.InvariantCulture) : None;
        if (English.TryGetValue(word, out value)) return value;
        string[] parts = word.Split('-');
        long ten, one;
        if (parts.Length == 2 && English.TryGetValue(parts[0], out ten) && English.TryGetValue(parts[1], out one)
            && ten >= 20 && one > 0 && one < 10) return ten + one;
        return Scale(word) > 0 ? None : Compound(word);
    }

    /// <summary>German writes a number as one word: zweitausenddreihundertfünfundzwanzig.</summary>
    private static long Compound(string word)
    {
        int cut = word.IndexOf("tausend", StringComparison.Ordinal);
        if (cut >= 0) return Joined(word, cut, 7, 1000);
        cut = word.IndexOf("hundert", StringComparison.Ordinal);
        if (cut >= 0) return Joined(word, cut, 7, 100);
        long value;
        if (German.TryGetValue(word, out value)) return value;
        cut = word.IndexOf("und", StringComparison.Ordinal);
        if (cut <= 0) return None;
        string one = word.Substring(0, cut);
        long unit = one == "ein" ? 1 : Lookup(one);
        long ten = Lookup(word.Substring(cut + 3));
        return unit > 0 && unit < 10 && ten >= 20 ? ten + unit : None;
    }

    private static long Joined(string word, int cut, int length, long scale)
    {
        string left = word.Substring(0, cut);
        string right = word.Substring(cut + length);
        long factor = left == "" || left == "ein" ? 1 : Compound(left);
        if (factor <= 0 || factor >= (scale == 100 ? 100 : 1000)) return None;
        if (right == "") return factor * scale;
        if (right.StartsWith("und") && Compound(right.Substring(3)) > 0) right = right.Substring(3);
        long rest = Compound(right);
        return rest <= 0 || rest >= scale ? None : factor * scale + rest;
    }

    private static long Lookup(string word)
    {
        long value;
        return German.TryGetValue(word, out value) ? value : None;
    }

    /// <summary>zweieinhalb becomes 2,5.</summary>
    private static string Half(string word)
    {
        if (word == "anderthalb" || word == "eineinhalb") return "1,5";
        if (!word.EndsWith("einhalb")) return null;
        long value = Compound(word.Substring(0, word.Length - 7));
        return value > 0 ? Text(value) + ",5" : null;
    }

    /// <summary>In front of a month, "vierundzwanzigsten" becomes "24.".</summary>
    private static string Date(List<Word> words, ref int next)
    {
        if (!Continues(words, next + 1) || !Months.Contains(Key(words, next + 1))) return null;
        string word = Key(words, next);
        string stem = new[] { "ten", "ter", "te" }.Where(word.EndsWith).Select(end => word.Substring(0, word.Length - end.Length)).FirstOrDefault();
        if (stem == null) return null;
        long day = stem == "ers" ? 1 : stem == "drit" ? 3 : stem == "sieb" ? 7 : stem == "ach" ? 8
            : stem.EndsWith("s") && Compound(stem.Substring(0, stem.Length - 1)) >= 20 ? Compound(stem.Substring(0, stem.Length - 1)) : Compound(stem);
        if (day < 1 || day > 31) return null;
        next++;
        return Text(day) + ".";
    }

    // ---- Helpers ----

    /// <summary>The word in lower case and without punctuation, or nothing outside the list.</summary>
    private static string Key(List<Word> words, int i)
    {
        return i < 0 || i >= words.Count ? "" : words[i].Core.ToLowerInvariant();
    }

    /// <summary>The word belongs to the one before it: no comma or full stop in between.</summary>
    private static bool Continues(List<Word> words, int i)
    {
        return i > 0 && i < words.Count && words[i - 1].Punctuation == "";
    }

    private static bool IsDigits(string text)
    {
        return text != "" && text.All(letter => letter >= '0' && letter <= '9');
    }

    private static string Text(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
