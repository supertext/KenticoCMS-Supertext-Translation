using Supertext.Kentico.Xperience.Translation.Sdk.V1;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>An Xperience content language as the mapping sees it.</summary>
/// <param name="Name">The language's code name (<c>ContentLanguageName</c>), e.g. <c>en</c>, <c>german</c>. The mapping is keyed by it.</param>
/// <param name="Culture">Its culture format (<c>ContentLanguageCultureFormat</c>), e.g. <c>de-CH</c>; may be empty.</param>
/// <param name="DisplayName">Shown in messages and on the settings pages.</param>
public sealed record ContentLanguage(string Name, string Culture, string DisplayName)
{
    /// <summary>What the SDK's rules look at: the culture format, else the code name.</summary>
    public string Code => string.IsNullOrWhiteSpace(Culture) ? Name : Culture.Trim();
}

/// <summary>
/// Xperience content languages → Supertext language codes, by the Supertext SDK's rules (<c>Languages</c>,
/// the same in every Supertext plugin): the <b>Language mapping</b> setting (a select per content language,
/// keyed by the language's code name) wins; else the language's culture format (<c>de-CH</c>, <c>es</c>) when it
/// equals a Supertext code apart from case and <c>_</c>/<c>-</c>; else the SDK's default where one is obvious
/// (<c>de-DE</c> for <c>de</c>, <c>en-US</c> for <c>en</c>, <c>es</c> for <c>es-ES</c>); anything else (<c>en-IE</c>,
/// <c>de-LI</c>, <c>gsw</c>) is the error <c>unsupported_language</c> and nothing is sent. One mapping serves
/// both directions: as the source, a mapped code is sent in its source form (<c>de-CH</c> → <c>de</c>).
/// No Xperience dependency (unit-tested).
/// </summary>
public static class LanguageMapping
{
    /// <summary>Supertext's targets sorted by English name, for the mapping drop-down.</summary>
    public static IReadOnlyList<TargetLanguage> TargetOptions => Languages.TargetOptions();

    /// <summary>What the mapping page preselects for a language without a stored code: the exact match, else the SDK default, else null.</summary>
    public static string SuggestTarget(ContentLanguage language)
        => Languages.SuggestTarget(language.Code) ?? (language.Code == language.Name ? null : Languages.SuggestTarget(language.Name));

    /// <summary>The Supertext target code for a content language.</summary>
    /// <exception cref="SupertextException"><c>unsupported_language</c> when the language is neither mapped, nor a Supertext code, nor has a default.</exception>
    public static string Target(ContentLanguage language, IReadOnlyDictionary<string, string> mapping)
    {
        var mapped = Mapped(language, mapping);
        if (mapped is not null)
        {
            return mapped;
        }
        return SuggestTarget(language) ?? Languages.Target(language.Code);
    }

    /// <summary>The target code, or null when the language has none yet (for the mapping page).</summary>
    public static string TargetOrNull(ContentLanguage language, IReadOnlyDictionary<string, string> mapping)
    {
        try
        {
            return Target(language, mapping);
        }
        catch (SupertextException)
        {
            return null;
        }
    }

    /// <summary>The Supertext source code for a content language (<c>de-CH</c> → <c>de</c>).</summary>
    /// <exception cref="SupertextException"><c>unsupported_language</c>.</exception>
    public static string Source(ContentLanguage language, IReadOnlyDictionary<string, string> mapping)
    {
        var mapped = Mapped(language, mapping);
        if (mapped is not null)
        {
            return Languages.MatchSource(mapped) ?? mapped;
        }
        var source = Languages.MatchSource(language.Code) ?? Languages.MatchSource(language.Name);
        return source ?? Languages.Source(language.Code);
    }

    /// <summary>Whether Supertext offers formal/informal for a target code; null for a code that isn't in the SDK's list.</summary>
    public static bool? SupportsPoliteness(string target) => Languages.SupportsPoliteness(target);

    /// <summary>
    /// The form of address to send for a target: the setting, except the default for a target Supertext
    /// offers no formal/informal choice for (English, Swiss German, Romansh, Albanian, Serbian), which it
    /// would reject. Unknown (mapped) codes get the setting.
    /// </summary>
    public static Politeness PolitenessFor(string target, string politeness)
        => politeness switch
        {
            "more" when SupportsPoliteness(target) != false => Politeness.More,
            "less" when SupportsPoliteness(target) != false => Politeness.Less,
            _ => Politeness.Default,
        };

    /// <summary>The stored mapping without blank entries; codes trimmed, code names compared ignoring case.</summary>
    public static IReadOnlyDictionary<string, string> Clean(IReadOnlyDictionary<string, string> mapping)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, code) in mapping ?? new Dictionary<string, string>())
        {
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(code))
            {
                result[name.Trim()] = code.Trim();
            }
        }
        return result;
    }

    private static string Mapped(ContentLanguage language, IReadOnlyDictionary<string, string> mapping)
    {
        if (mapping is null)
        {
            return null;
        }
        foreach (var (name, code) in mapping)
        {
            if (string.Equals(name?.Trim(), language.Name?.Trim(), StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(code))
            {
                return code.Trim();
            }
        }
        return null;
    }
}
