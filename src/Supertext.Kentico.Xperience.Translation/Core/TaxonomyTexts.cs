using Supertext.Kentico.Xperience.Translation.Sdk.V1;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>One tag's texts in one language.</summary>
/// <param name="TagGuid">The tag (<c>TagGUID</c>).</param>
/// <param name="Title">Its title (the name editors see and select).</param>
/// <param name="Description">Its description.</param>
public sealed record TagTexts(Guid TagGuid, string Title, string Description);

/// <summary>A taxonomy's texts in one language: its title and those of its tags.</summary>
public sealed record TaxonomyTexts(string Title, IReadOnlyList<TagTexts> Tags)
{
    /// <summary>Xperience's limit for taxonomy and tag titles (the edit forms validate 200 characters).</summary>
    public const int TitleMaxLength = 200;

    /// <summary>The key of the taxonomy's title.</summary>
    public const string TaxonomyTitleKey = "taxonomy.title";

    /// <summary>The key of a tag's title.</summary>
    public static string TitleKey(Guid tag) => "tag." + tag.ToString("N") + ".title";

    /// <summary>The key of a tag's description.</summary>
    public static string DescriptionKey(Guid tag) => "tag." + tag.ToString("N") + ".description";

    /// <summary>Every text by key.</summary>
    public IReadOnlyDictionary<string, string> ByKey()
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal) { [TaxonomyTitleKey] = Title };
        foreach (var tag in Tags ?? [])
        {
            texts[TitleKey(tag.TagGuid)] = tag.Title;
            texts[DescriptionKey(tag.TagGuid)] = tag.Description;
        }
        return texts;
    }

    /// <summary>
    /// The segments to translate into one language: every non-blank text of the default language (the source)
    /// whose translation is still empty, or every one with <paramref name="overwrite"/>. Plain text only.
    /// </summary>
    /// <param name="source">The texts in the default language.</param>
    /// <param name="existing">The target language's current translations (missing: none yet).</param>
    /// <param name="overwrite">Translate texts that already have a translation too.</param>
    public static List<KeyValuePair<string, Segment>> Segments(TaxonomyTexts source, TaxonomyTexts existing, bool overwrite)
    {
        var current = existing?.ByKey() ?? new Dictionary<string, string>();
        var segments = new List<KeyValuePair<string, Segment>>();
        foreach (var (key, text) in source.ByKey())
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }
            if (!overwrite && current.TryGetValue(key, out var translated) && !string.IsNullOrWhiteSpace(translated))
            {
                continue;
            }
            segments.Add(new(key, new Segment(text)));
        }
        return segments;
    }

    /// <summary>
    /// A translated title made fit for Xperience: one line, at most <see cref="TitleMaxLength"/> characters (cut
    /// at a word boundary), or null when the translation came back blank.
    /// </summary>
    public static string FitTitle(string translated)
    {
        var value = string.Join(' ', (translated ?? string.Empty).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return value.Length == 0 ? null : TranslatableFields.FitToSize(value, TitleMaxLength, isHtml: false);
    }
}
