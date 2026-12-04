using System.Globalization;

namespace Earshot.Core;

/// <summary>
/// Interface language: Spanish when the Windows display language is Spanish, English otherwise.
/// Override with the EARSHOT_LANG environment variable or the app's "Language" setting ("es" or "en").
/// </summary>
public static class Lang
{
    public static bool Spanish { get; private set; } =
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

    static Lang() => Set(Environment.GetEnvironmentVariable("EARSHOT_LANG"));

    /// <summary>"es" or "en" forces a language; anything else keeps the current one.</summary>
    public static void Set(string? code)
    {
        if (string.Equals(code, "es", StringComparison.OrdinalIgnoreCase)) Spanish = true;
        else if (string.Equals(code, "en", StringComparison.OrdinalIgnoreCase)) Spanish = false;
    }

    public static string T(string es, string en) => Spanish ? es : en;

    /// <summary>Percentage the way each language writes it: "80 %" in Spanish, "80%" in English.</summary>
    public static string Pct(int value) => Spanish ? $"{value} %" : $"{value}%";
}
