using Supertext.Kentico.Xperience.Translation.Sdk.V1;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>A field of a content type as the translation sees it.</summary>
/// <param name="Name">The field's column name (also the segment key).</param>
/// <param name="DataType">Xperience's data type (<c>text</c>, <c>longtext</c>, <c>richtexthtml</c>, …).</param>
/// <param name="Component">The form component it is edited with (<c>Kentico.Administration.TextInput</c>, …); may be empty.</param>
/// <param name="IncludeInTranslation">The field's <b>Include in translation</b> setting (the same one AIRA uses; on by default).</param>
/// <param name="Size">The field's maximum length for <c>text</c> fields; 0 = no limit.</param>
public sealed record FieldDefinition(string Name, string DataType, string Component, bool IncludeInTranslation, int Size = 0);

/// <summary>
/// Which fields are sent to Supertext, and how. In one place, so <c>docs/USER_GUIDE.md</c> → <i>What is
/// translated</i> can say exactly the same. No Xperience dependency (unit-tested).
/// </summary>
public static class TranslatableFields
{
    /// <summary>The segment key of the item's display name (its name in the content tree and Content hub).</summary>
    public const string DisplayNameKey = "__displayName";

    /// <summary>Data types whose values are text readers read. Rich text is sent as HTML, the others as plain text.</summary>
    public static readonly IReadOnlySet<string> TextDataTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "text", "longtext", "richtexthtml" };

    /// <summary>The rich text data type: sent as one HTML segment per field.</summary>
    public const string RichTextDataType = "richtexthtml";

    /// <summary>
    /// Form components whose text fields hold values that aren't prose (code, identifiers, addresses, choices):
    /// never sent, even when the field's data type is text.
    /// </summary>
    public static readonly IReadOnlySet<string> ExcludedComponents = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Kentico.Administration.CodeEditor",
        "Kentico.Administration.CodeName",
        "Kentico.Administration.NamespaceCodeName",
        "Kentico.Administration.Email",
        "Kentico.Administration.Link",
        "Kentico.Administration.DropDownSelector",
        "Kentico.Administration.PersistentDropDownSelector",
        "Kentico.Administration.RadioGroup",
        "Kentico.Administration.IconSelector",
        "Kentico.Administration.ExtensionSelector",
        "Kentico.Administration.ObjectCodeNameSelector",
        "Kentico.Administration.ObjectGuidSelector",
        "Kentico.Administration.ObjectIdSelector",
        "Kentico.Administration.SingleObjectIdSelector",
        "Kentico.Administration.TagSelector",
        "Kentico.Administration.MultiTagSelector",
        "Kentico.Administration.DateTimeString",
        "Kentico.Administration.ConditionBuilder",
    };

    /// <summary>Whether a field is sent: a text data type, <b>Include in translation</b> on, not edited with a non-prose component, and a value that isn't blank.</summary>
    public static bool IsTranslatable(FieldDefinition field, object value)
        => field is not null
            && field.IncludeInTranslation
            && TextDataTypes.Contains(field.DataType ?? string.Empty)
            && !ExcludedComponents.Contains(field.Component ?? string.Empty)
            && value is string text
            && !string.IsNullOrWhiteSpace(text);

    /// <summary>
    /// The segments for one item: its display name, then every translatable field in form order. Rich text
    /// goes as one HTML segment per field (formatting and links as inline tags, translated as a whole); the
    /// others as plain text.
    /// </summary>
    public static List<KeyValuePair<string, Segment>> Segments(string displayName, IEnumerable<FieldDefinition> fields, IReadOnlyDictionary<string, object> values)
    {
        var segments = new List<KeyValuePair<string, Segment>>();
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            segments.Add(new(DisplayNameKey, new Segment(displayName)));
        }
        foreach (var field in fields ?? [])
        {
            if (field.Name == DisplayNameKey || segments.Exists(s => s.Key == field.Name))
            {
                continue;
            }
            if (values.TryGetValue(field.Name, out var value) && IsTranslatable(field, value))
            {
                var isHtml = string.Equals(field.DataType, RichTextDataType, StringComparison.OrdinalIgnoreCase);
                segments.Add(new(field.Name, new Segment((string)value, isHtml)));
            }
        }
        return segments;
    }

    /// <summary>
    /// A translated display name, made fit for Xperience: one line, at most <paramref name="maxLength"/>
    /// characters (Xperience limits display names to 100), the source name if the translation came back blank.
    /// </summary>
    public static string DisplayName(string translated, string source, int maxLength = 100)
    {
        var value = string.Join(' ', (translated ?? string.Empty).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (value.Length == 0)
        {
            value = (source ?? string.Empty).Trim();
        }
        return Cut(value, maxLength);
    }

    /// <summary>
    /// A translated plain-text value, cut to the field's size if it has one (<paramref name="size"/> &gt; 0), so
    /// the draft can be saved: German and French run longer than English. Rich text is never cut.
    /// </summary>
    public static string FitToSize(string value, int size, bool isHtml)
        => isHtml || size <= 0 || value is null || value.Length <= size ? value : Cut(value, size);

    /// <summary>At most <paramref name="max"/> characters, at a word boundary where one is in the second half.</summary>
    private static string Cut(string value, int max)
    {
        if (value.Length <= max)
        {
            return value;
        }
        var cut = value[..max];
        var space = cut.LastIndexOf(' ');
        return (space >= max / 2 ? cut[..space] : cut).TrimEnd();
    }
}
