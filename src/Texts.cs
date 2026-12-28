using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace KotamonAutopilot
{
    // Translates the on-screen texts, which are written in English in the code.
    // A line such as "Items 120   Bags 3" is translated piece by piece: every known text found in it is replaced,
    // while numbers and unknown words, like the names of the items, stay as they are.
    public static partial class Texts
    {
        public static string Current { get; private set; } = "en";

        private static Dictionary<string, string> _translations = BuildTranslations("en");      // from English to the current language
        private static Regex _anyText = BuildRegex(_translations);                              // finds any of the known texts
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();    // lines already translated

        // Used by tools\check-texts.
        public static IEnumerable<string> Languages { get { return Table.Keys; } }
        public static int KeyCount { get { return Keys.Split('|').Length; } }
        public static int Count(string language) { return Table[language].Split('|').Length; }

        // Start of the language's English name, and the mod's code for it.
        private static readonly string[,] LanguageNames =
        {
            { "italian", "it" }, { "engl", "en" }, { "fren", "fr" }, { "germ", "de" }, { "span", "es" }, { "portug", "pt" },
            { "dutch", "nl" }, { "czech", "cs" }, { "pol", "pl" }, { "turk", "tr" }, { "russ", "ru" }, { "ukr", "uk" },
            { "japan", "ja" }, { "kor", "ko" }, { "chin", "zh" }
        };

        // From the code or name of the game's language to the mod's own code. English if it is unknown.
        public static string Pick(string code, string name)
        {
            code = (code ?? "").Trim().ToLowerInvariant().Replace('_', '-');
            name = (name ?? "").Trim().ToLowerInvariant();

            // Special cases: Brazilian Portuguese has its own texts, and Norwegian has several codes.
            if (code.StartsWith("pt-br") || (name.Contains("portug") && name.Contains("bra"))) return "pt-br";
            if (code.StartsWith("nb") || code.StartsWith("nn") || name.StartsWith("norw") || name.StartsWith("norsk")) return "no";

            // The code without the country: "en-US" becomes "en".
            string shortCode = code.Split('-')[0];
            if (shortCode == "en" || Table.ContainsKey(shortCode)) return shortCode;

            // No usable code: try the name.
            if (name.Contains("simplified")) return "zh";
            for (int i = 0; i < LanguageNames.GetLength(0); i++)
                if (name.StartsWith(LanguageNames[i, 0])) return LanguageNames[i, 1];
            return "en";
        }

        // Changes language. Returns false if it was already the current one.
        public static bool Use(string language)
        {
            if (language == Current) return false;
            _translations = BuildTranslations(language);
            _anyText = BuildRegex(_translations);
            Cache.Clear();
            Current = language;
            return true;
        }

        // Translates a line. The panels are drawn several times per frame, so results are kept in a cache.
        public static string Tr(string line)
        {
            if (string.IsNullOrEmpty(line)) return "";
            if (_translations.Count == 0) return line;      // English
            string translated;
            if (Cache.TryGetValue(line, out translated)) return translated;
            if (Cache.Count > 400) Cache.Clear();           // the numbers keep changing: don't let it grow forever
            translated = _anyText.Replace(line, TranslateMatch);
            Cache[line] = translated;
            return translated;
        }

        // A translated line, tidied up for the panels: it starts with a capital letter, and French puts a space before colons.
        public static string ForPanel(string line)
        {
            string text = Tr(line);
            if (Current == "fr") text = text.Replace(" : ", ": ").Replace(": ", " : ");
            if (text.Length == 0 || !char.IsLower(text[0])) return text;
            char first = Current == "tr" && text[0] == 'i' ? '\u0130' : char.ToUpperInvariant(text[0]);     // Turkish has a dotted capital I
            return first + text.Substring(1);
        }

        // Translates one text found in a line, putting its numbers back in place of the # signs.
        private static string TranslateMatch(Match match)
        {
            string withoutNumbers = Regex.Replace(match.Value, "[0-9]+", "#"), translation;
            if (!_translations.TryGetValue(match.Value, out translation) && !_translations.TryGetValue(withoutNumbers, out translation)) return match.Value;
            MatchCollection numbers = Regex.Matches(match.Value, "[0-9]+");
            var result = new StringBuilder();
            int used = 0;
            foreach (char c in translation)
            {
                if (c == '#' && used < numbers.Count) result.Append(numbers[used++].Value);
                else result.Append(c);
            }
            return result.ToString();
        }

        private static Dictionary<string, string> BuildTranslations(string language)
        {
            var translations = new Dictionary<string, string>();
            if (language == "en") return translations;      // nothing to translate
            if (language == "it") foreach (var pair in RareItalian) translations[pair.Key] = pair.Value;
            string[] keys = Keys.Split('|'), values = Table[language].Split('|');
            for (int i = 0; i < keys.Length && i < values.Length; i++) translations[keys[i]] = values[i];
            return translations;
        }

        // A regular expression that matches any of the texts, only as whole words.
        private static Regex BuildRegex(Dictionary<string, string> translations)
        {
            var texts = new List<string>(translations.Keys);
            texts.Sort((a, b) => b.Length.CompareTo(a.Length));     // the longest first, or "Cards" would hide "Cards done"
            var patterns = new List<string>();
            foreach (string text in texts) patterns.Add(Regex.Escape(text).Replace("\\#", "[0-9]+").Replace("#", "[0-9]+"));
            return new Regex("(?<!\\w)(?:" + string.Join("|", patterns) + ")(?!\\w)");
        }
    }
}
