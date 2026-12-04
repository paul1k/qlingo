using System.Text.Encodings.Web;
using System.Text.Json;

namespace QLingo;

sealed class Settings
{
    /// <summary>Show a popup with the translation of the selected text.</summary>
    public string Hotkey { get; set; } = "Ctrl+Pause";

    /// <summary>Replace the selected text with its translation right away.</summary>
    public string ReplaceHotkey { get; set; } = "Ctrl+Shift+Pause";

    /// <summary>Replace the text that has just been typed with its translation.</summary>
    public string TranslateTypedHotkey { get; set; } = "Alt+Pause";

    /// <summary>Retype the last typed word in the next keyboard layout.</summary>
    public string LayoutWordHotkey { get; set; } = "Pause";

    /// <summary>Retype everything that has just been typed in the next keyboard layout.</summary>
    public string LayoutLineHotkey { get; set; } = "Ctrl+Alt+Pause";

    /// <summary>Convert the selected text to the next keyboard layout.</summary>
    public string LayoutSelectionHotkey { get; set; } = "Shift+Pause";

    /// <summary>All hotkeys, in the order of the settings window.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string[] Hotkeys => new[] { TranslateTypedHotkey, Hotkey, ReplaceHotkey, LayoutWordHotkey, LayoutLineHotkey, LayoutSelectionHotkey };

    /// <summary>Target language (ISO code).</summary>
    public string TargetLanguage { get; set; } = "be";

    /// <summary>Second language: used when the selected text is already in the target (main) language.</summary>
    public string FallbackLanguage { get; set; } = "en";

    /// <summary>Whether text already in the main language is translated to <see cref="FallbackLanguage"/> (else left as is).</summary>
    public bool TranslateToSecond { get; set; } = false;

    /// <summary>"system", "light" or "dark".</summary>
    public string Theme { get; set; } = "system";

    /// <summary>UI language ("be", "en"); empty string follows the system language.</summary>
    public string UiLanguage { get; set; } = "";

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "qLingo", "settings.json");

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Set by <see cref="Load"/> when the file couldn't be read: where its copy was saved. The user should
    /// be told; the message is built by the caller so it uses the UI language chosen after loading.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CorruptFileCopy { get; private set; }

    public static Settings Load()
    {
        if (!File.Exists(FilePath))
        {
            var fresh = new Settings();
            fresh.Save();
            return fresh;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), JsonOptions) ?? new Settings();
            loaded.Normalize();
            return loaded;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Never overwrite a broken file silently: keep a copy so the user's edits aren't lost.
            var backup = FilePath + ".bak";
            try { File.Copy(FilePath, backup, overwrite: true); } catch { backup = FilePath; }
            return new Settings { CorruptFileCopy = backup };
        }
    }

    /// <summary>The language passed to the translator as fallback, or null when it's turned off.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? EffectiveFallback => TranslateToSecond ? FallbackLanguage : null;

    public Settings Clone() => (Settings)MemberwiseClone();

    /// <summary>Replaces nulls (e.g. "Hotkey": null in the file) with defaults.</summary>
    void Normalize()
    {
        var d = new Settings();
        Hotkey ??= d.Hotkey;
        ReplaceHotkey ??= "";
        TranslateTypedHotkey ??= "";
        LayoutWordHotkey ??= "";
        LayoutLineHotkey ??= "";
        LayoutSelectionHotkey ??= "";
        if (string.IsNullOrWhiteSpace(TargetLanguage)) TargetLanguage = d.TargetLanguage;
        if (string.IsNullOrWhiteSpace(FallbackLanguage))
        {
            // Older files used an empty second language for "do nothing".
            FallbackLanguage = d.FallbackLanguage;
            TranslateToSecond = false;
        }
        UiLanguage ??= "";
        Theme ??= d.Theme;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // Not critical.
        }
    }
}
