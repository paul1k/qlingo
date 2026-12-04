using System.Globalization;
using QLingo.Resources;

namespace QLingo;

/// <summary>Switches the UI language. Texts live in Resources/Strings*.resx.</summary>
static class Localization
{
    /// <summary>UI culture the app started with; used for the "system default" option.</summary>
    static readonly CultureInfo SystemUICulture = CultureInfo.CurrentUICulture;

    /// <summary>Available UI languages, each named in its own language so it's recognizable whatever is active.</summary>
    public static readonly (string Code, string NativeName)[] UiLanguages =
    {
        ("be", "Беларуская"),
        (BelarusianLatin.Code, "Biełaruskaja łacinka"), // Strings.be-Latn.resx is generated from Strings.be.resx
        ("en", "English"),
    };

    /// <summary>
    /// The code exactly as listed in <see cref="UiLanguages"/>, or "" (system default) when it isn't one of them —
    /// e.g. a hand-edited settings file with "EN" or a language that has no resources.
    /// </summary>
    public static string NormalizeUiLanguage(string? code) =>
        UiLanguages.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)).Code ?? "";

    /// <param name="code">"be", "en", or empty for the system language (falls back to English if unsupported).</param>
    public static void Apply(string? code)
    {
        var culture = SystemUICulture;
        if (!string.IsNullOrEmpty(code))
        {
            try { culture = CultureInfo.GetCultureInfo(code); }
            catch (CultureNotFoundException) { }
        }

        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Strings.Culture = null; // resolve through CurrentUICulture
    }

    /// <summary>Name without the parenthesised part ("Biełaruskaja łacinka (…)" → "Biełaruskaja łacinka"); upper-case code if unknown.</summary>
    public static string ShortLanguageName(string code)
    {
        var name = LanguageName(code);
        if (name == code) return code.ToUpperInvariant();
        int i = name.IndexOf(" (", StringComparison.Ordinal);
        return i > 0 ? name[..i] : name;
    }

    /// <summary>Two-letter code shown on the tray icon and in the menu status ("zh-CN" → "ZH", Łacinka → "ŁA").</summary>
    public static string ShortCode(string code) =>
        BelarusianLatin.IsCode(code) ? "ŁA" : code.Split('-')[0].ToUpperInvariant();

    /// <summary>Localized name of a translation language ("zh-CN" → Lang_zh_CN); the code itself if unknown.</summary>
    public static string LanguageName(string code) =>
        Strings.ResourceManager.GetString("Lang_" + code.Replace('-', '_'), Strings.Culture) ?? code;
}
