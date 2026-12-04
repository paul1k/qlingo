using System.Text;
using System.Text.Json;
using QLingo.Resources;

namespace QLingo;

sealed record Translation(string Text, string SourceLanguage, string TargetLanguage);

/// <summary>
/// Translation via free, keyless services. If one is unavailable (e.g. Google temporarily
/// blocks the network), the next one is tried.
/// </summary>
static class Translator
{
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) qLingo/1.0");
        return http;
    }

    delegate Task<Translation> Provider(string text, string target, CancellationToken ct);

    static readonly Provider[] Providers = { GoogleDictExtAsync, GoogleGtxAsync, MyMemoryAsync };

    /// <summary>
    /// Translates to <paramref name="target"/>. If the text is already in that language, to <paramref name="fallback"/>.
    /// </summary>
    public static async Task<Translation> TranslateAsync(string text, string target, string? fallback, CancellationToken ct = default)
    {
        var result = await TranslateToAsync(text, target, ct);
        if (!string.Equals(result.SourceLanguage, BaseLanguage(target), StringComparison.OrdinalIgnoreCase))
            return result;

        // The text is already in the target language (for Łacinka: already Belarusian) — use the fallback.
        if (!string.IsNullOrWhiteSpace(fallback) && !string.Equals(fallback, target, StringComparison.OrdinalIgnoreCase))
            result = await TranslateToAsync(text, fallback, ct);
        return result;
    }

    /// <summary>"be-Latn" → "be": what the services report as the detected source language.</summary>
    static string BaseLanguage(string language) =>
        BelarusianLatin.IsCode(language) ? "be" : language;

    /// <summary>
    /// Translates to <paramref name="target"/>. Belarusian Łacinka isn't offered by the services,
    /// so it is produced by translating to Belarusian and transliterating the result.
    /// </summary>
    static async Task<Translation> TranslateToAsync(string text, string target, CancellationToken ct)
    {
        if (!BelarusianLatin.IsCode(target))
            return await TranslateWithAnyAsync(text, target, ct);

        var cyrillic = await TranslateWithAnyAsync(text, "be", ct);
        return new Translation(BelarusianLatin.Transliterate(cyrillic.Text), cyrillic.SourceLanguage, target);
    }

    static async Task<Translation> TranslateWithAnyAsync(string text, string target, CancellationToken ct)
    {
        var errors = new List<string>();
        foreach (var provider in Providers)
        {
            try
            {
                var result = await provider(text, target, ct);
                if (!string.IsNullOrWhiteSpace(result.Text))
                    return result;
                errors.Add($"{provider.Method.Name}: {Strings.Translator_EmptyResponse}");
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Any provider failure (network, timeout, unexpected JSON shape) just moves on to the next one.
                errors.Add($"{provider.Method.Name}: {ex.Message}");
            }
        }
        throw new InvalidOperationException(Strings.Translator_AllFailed + "\n" + string.Join("\n", errors));
    }

    /// <summary>Endpoint used by the Google Translate Chrome extension.</summary>
    static async Task<Translation> GoogleDictExtAsync(string text, string target, CancellationToken ct)
    {
        var url = "https://clients5.google.com/translate_a/t?client=dict-chrome-ex&sl=auto&tl=" + Uri.EscapeDataString(target);
        using var json = await PostFormAsync(url, text, ct);
        var root = json.RootElement;

        // Response: ["translation","en"] or [["translation","en"]].
        var item = root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 && root[0].ValueKind == JsonValueKind.Array
            ? root[0]
            : root;
        var translated = item[0].GetString() ?? "";
        var src = item.GetArrayLength() > 1 ? item[1].GetString() ?? "?" : "?";
        return new Translation(translated, src, target);
    }

    static async Task<Translation> GoogleGtxAsync(string text, string target, CancellationToken ct)
    {
        var url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&dt=t&dj=1&tl=" + Uri.EscapeDataString(target);
        using var json = await PostFormAsync(url, text, ct);
        var root = json.RootElement;

        var sb = new StringBuilder();
        if (root.TryGetProperty("sentences", out var sentences))
        {
            foreach (var s in sentences.EnumerateArray())
            {
                if (s.TryGetProperty("trans", out var trans))
                    sb.Append(trans.GetString());
            }
        }
        var src = root.TryGetProperty("src", out var srcEl) ? srcEl.GetString() ?? "?" : "?";
        return new Translation(sb.ToString(), src, target);
    }

    /// <summary>MyMemory: limited to 500 bytes of UTF-8 per request.</summary>
    static async Task<Translation> MyMemoryAsync(string text, string target, CancellationToken ct)
    {
        // The limit is 500 bytes of UTF-8, not characters: about 250 characters of Cyrillic text.
        if (Encoding.UTF8.GetByteCount(text) > 500) throw new NotSupportedException(Strings.Translator_TextTooLong);

        var url = "https://api.mymemory.translated.net/get?langpair=Autodetect|" + Uri.EscapeDataString(target) +
                  "&q=" + Uri.EscapeDataString(text);
        using var response = await Http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        // Errors (bad language pair, exhausted quota) come back as HTTP 200 with the error message
        // in translatedText, so the status inside the body must be checked. It may be a number or a string.
        var root = json.RootElement;
        var status = root.TryGetProperty("responseStatus", out var st) ? st.ToString() : "";
        if (status != "200")
            throw new InvalidOperationException($"MyMemory status {status}");
        if (root.TryGetProperty("quotaFinished", out var quota) && quota.ValueKind == JsonValueKind.True)
            throw new InvalidOperationException("MyMemory quota finished");

        var data = root.GetProperty("responseData");
        var translated = data.GetProperty("translatedText").GetString() ?? "";
        if (translated.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(translated);
        var src = data.TryGetProperty("detectedLanguage", out var d) && d.ValueKind == JsonValueKind.String
            ? d.GetString()!.Split('-')[0]
            : "?";
        return new Translation(translated, src, target);
    }

    static async Task<JsonDocument> PostFormAsync(string url, string text, CancellationToken ct)
    {
        using var content = new FormUrlEncodedContent(new[] { KeyValuePair.Create("q", text) });
        using var response = await Http.PostAsync(url, content, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }
}
