// Checks the translations: every language must have all the texts, with the same numbers as the English ones.
// It also prints a few examples to read through. Returns 1 if there are problems.
using System.Reflection;
using System.Text.RegularExpressions;
using KotamonAutopilot;

Console.OutputEncoding = System.Text.Encoding.UTF8;
int problems = 0;

// Keys is private in the mod, so it is read by reflection.
var field = typeof(Texts).GetField("Keys", BindingFlags.NonPublic | BindingFlags.Static);
string[] keys = ((string)field.GetRawConstantValue()).Split('|');
// Texts that are the same in some languages.
string[] sameAllowed = { "Autopilot", "AUTOPILOT", "Rares", "Points" };

foreach (string language in Texts.Languages)
{
    if (Texts.Count(language) != Texts.KeyCount) Problem($"{language}: {Texts.Count(language)} instead of {Texts.KeyCount}");

    Texts.Use(language);
    foreach (string key in keys)
    {
        // Try each text with a real number in place of every #.
        string english = key.Replace("#", "1234");
        string translated = Texts.Tr(english);
        if (translated == english && !sameAllowed.Contains(key)) Problem($"{language}: untranslated '{english}'");
        if (translated.Contains('#')) Problem($"{language}: # left '{translated}'");
        int expected = key.Count(c => c == '#');
        int found = Regex.Matches(translated, "[0-9]+").Count(match => match.Value == "1234");
        if (found != expected) Problem($"{language}: numbers '{english}' -> '{translated}'");
    }
}

// Examples of real lines.
string[] examples =
{
    "AUTOPILOT  -  F8 to stop", "throwing the bag", "Items: 120   Bags: 3   Beers: 2", "Cards: 5   Rares: 1   Piles: 2", "Cards done: 7",
    "UNDER 1000 IN THE PILES: 3", "Can  412/1000  (18 here)", "DONE: no more cards to upgrade", "To clean: 12   Parts: 4",
    "Kotaang (Light, card 11 of 12) -> Foil", "      Kotaang (Light, card 11 of 12): 1", "Packs until Foil: 11", "      upgrading first: 12", "Points: 73/81   Copies: 5",
    "On average it comes out every 110 packs", "OUT OF BEER: waiting for energy", "Money: 6694", "card picked up",
    "opening a pack", "card unmarked", "F8   Autopilot", "close the album first"
};
foreach (string language in new[] { "it", "en", "fr", "de", "tr", "ja" })
{
    Texts.Use(language);
    Console.WriteLine("== " + language);
    foreach (string example in examples) Console.WriteLine("   " + Texts.ForPanel(example));
}

// How the game's languages are recognised, from their code and name.
(string Code, string Name, string Expected)[] gameLanguages =
{
    ("it", "Italian", "it"), ("en-US", "English", "en"), ("pt-BR", "Portuguese (Brazil)", "pt-br"), ("pt-PT", "Portuguese", "pt"),
    ("zh-CN", "Chinese (Simplified)", "zh"), ("nb", "Norwegian", "no"), ("", "Italian", "it"), ("", "Korean", "ko"),
    ("xx", "Klingon", "en"), ("es-ES", "Spanish", "es"), ("", "Simplified Chinese", "zh")
};
foreach (var (code, name, expected) in gameLanguages)
{
    string picked = Texts.Pick(code, name);
    if (picked != expected) Problem($"language '{code}' / '{name}': {picked} instead of {expected}");
}

Console.WriteLine($"problems: {problems}");
return problems == 0 ? 0 : 1;

void Problem(string text)
{
    problems++;
    Console.WriteLine(text);
}
