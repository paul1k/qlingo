using System.Text;

namespace QLingo;

/// <summary>
/// Transliterates Belarusian Cyrillic into Belarusian Łacinka (modern rules):
/// л → ł / l (soft), е ё ю я → je/ie/e…, soft sign → ź ś ć ń l, ў → ŭ, х → ch.
/// Non-Belarusian characters are passed through unchanged.
/// </summary>
static class BelarusianLatin
{
    /// <summary>Language code used for the "Belarusian Łacinka" translation target.</summary>
    public const string Code = "be-Latn";

    public static bool IsCode(string? language) => string.Equals(language, Code, StringComparison.OrdinalIgnoreCase);

    static readonly Dictionary<char, string> Simple = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "h", ['ґ'] = "g", ['д'] = "d", ['ж'] = "ž",
        ['й'] = "j", ['к'] = "k", ['м'] = "m", ['о'] = "o", ['п'] = "p", ['р'] = "r", ['т'] = "t",
        ['у'] = "u", ['ў'] = "ŭ", ['ф'] = "f", ['х'] = "ch", ['ч'] = "č", ['ш'] = "š", ['ы'] = "y",
        ['э'] = "e",
        // Russian letters that occasionally appear in Belarusian text.
        ['и'] = "i", ['щ'] = "šč", ['ъ'] = "",
    };

    /// <summary>Consonants that take an acute accent before the soft sign.</summary>
    static readonly Dictionary<char, (string Hard, string Soft)> Softenable = new()
    {
        ['з'] = ("z", "ź"), ['н'] = ("n", "ń"), ['с'] = ("s", "ś"), ['ц'] = ("c", "ć"),
    };

    /// <summary>Iotated vowels and their Latin vowel.</summary>
    static readonly Dictionary<char, string> Iotated = new()
    {
        ['е'] = "e", ['ё'] = "o", ['ю'] = "u", ['я'] = "a",
    };

    const string Consonants = "бвгґджзйклмнпрстфхцчшщ";
    const string Apostrophes = "'’ʼ";

    /// <summary>Letters before which л is soft (l instead of ł).</summary>
    const string SoftenL = "ьеёюяі";

    public static string Transliterate(string text)
    {
        var sb = new StringBuilder(text.Length + text.Length / 4);
        for (int i = 0; i < text.Length; i++)
        {
            char original = text[i];
            char c = char.ToLowerInvariant(original);
            char prev = i > 0 ? char.ToLowerInvariant(text[i - 1]) : '\0';
            char next = i + 1 < text.Length ? char.ToLowerInvariant(text[i + 1]) : '\0';
            if (c == 'л' && next == 'л')
            {
                // A doubled л is soft or hard as a whole, so look past it: вяселле → viasielle, мулла → mułła.
                int j = i + 1;
                while (j < text.Length && char.ToLowerInvariant(text[j]) == 'л') j++;
                next = j < text.Length ? char.ToLowerInvariant(text[j]) : '\0';
            }

            string? latin = Convert(c, prev, next);
            if (latin is null)
            {
                sb.Append(original);
                continue;
            }

            if (char.IsUpper(original) && latin.Length > 0)
            {
                // ЯК → JAK, but Як → Jak.
                bool alone = !(i + 1 < text.Length && char.IsLetter(text[i + 1])) && !(i > 0 && char.IsLetter(text[i - 1]));
                bool allCaps = alone
                    ? LineIsAllCaps(text, i)
                    : (i + 1 < text.Length && char.IsUpper(text[i + 1])) ||
                      (i > 0 && char.IsUpper(text[i - 1]) && !(i + 1 < text.Length && char.IsLower(text[i + 1])));
                latin = allCaps ? latin.ToUpperInvariant() : char.ToUpperInvariant(latin[0]) + latin[1..];
            }
            sb.Append(latin);
        }
        return sb.ToString();
    }

    /// <summary>
    /// A one-letter word has no neighbours to tell "Я" in ordinary text from "Я" in a line typed in capitals,
    /// so its line decides: Я ЛЮБЛЮ → JA LUBLU, but Я люблю → Ja lublu and a lone Я → Ja.
    /// </summary>
    static bool LineIsAllCaps(string text, int i)
    {
        int start = text.LastIndexOf('\n', i) + 1;
        int end = text.IndexOf('\n', i);
        if (end < 0) end = text.Length;

        bool otherCapital = false;
        for (int j = start; j < end; j++)
        {
            if (char.IsLower(text[j])) return false;
            if (j != i && char.IsUpper(text[j])) otherCapital = true;
        }
        return otherCapital;
    }

    /// <returns>The Latin form, or null if <paramref name="c"/> isn't a Belarusian letter.</returns>
    static string? Convert(char c, char prev, char next)
    {
        if (Iotated.TryGetValue(c, out var vowel))
        {
            if (prev == 'л') return vowel;                       // ля → la
            if (Consonants.Contains(prev)) return "i" + vowel;  // ня → nia
            return "j" + vowel;                                 // word start, after a vowel, ь, ў or apostrophe
        }

        switch (c)
        {
            case 'і':
                return prev == 'ь' || Apostrophes.Contains(prev) ? "ji" : "i";
            case 'л':
                return SoftenL.Contains(next) ? "l" : "ł";
            case 'ь':
                return ""; // already expressed by the preceding consonant
        }

        if (Softenable.TryGetValue(c, out var forms))
            return next == 'ь' ? forms.Soft : forms.Hard;

        if (Apostrophes.Contains(c) && Consonants.Contains(prev) && (Iotated.ContainsKey(next) || next == 'і'))
            return ""; // the separating apostrophe becomes the "j" of the next vowel: сям'я → siamja

        return Simple.TryGetValue(c, out var latin) ? latin : null;
    }
}
