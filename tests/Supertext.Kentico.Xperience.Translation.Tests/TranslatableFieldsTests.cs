using Supertext.Kentico.Xperience.Translation.Core;
using Xunit;

namespace Supertext.Kentico.Xperience.Translation.Tests;

/// <summary>Which fields are sent, and how (docs/USER_GUIDE.md → What is translated).</summary>
public class TranslatableFieldsTests
{
    private static FieldDefinition Field(string name, string type, string component = "Kentico.Administration.TextInput", bool include = true, int size = 0)
        => new(name, type, component, include, size);

    [Fact]
    public void Text_long_text_and_rich_text_are_sent_with_the_display_name_first()
    {
        FieldDefinition[] fields =
        [
            Field("Title", "text"),
            Field("Teaser", "longtext", "Kentico.Administration.TextArea"),
            Field("Body", "richtexthtml", "Kentico.Administration.RichTextEditor"),
            Field("Published", "datetime", "Kentico.Administration.DateTimeInput"),
            Field("Rating", "integer", "Kentico.Administration.NumberInput"),
        ];
        var values = new Dictionary<string, object>
        {
            ["Title"] = "Hello",
            ["Teaser"] = "Line 1\nLine 2",
            ["Body"] = "<p>Our <b>new</b> shop</p>",
            ["Published"] = DateTime.UtcNow,
            ["Rating"] = 5,
        };

        var segments = TranslatableFields.Segments("Home page", fields, values);

        Assert.Equal([TranslatableFields.DisplayNameKey, "Title", "Teaser", "Body"], segments.Select(s => s.Key));
        Assert.False(segments[1].Value.Html);
        Assert.False(segments[2].Value.Html);
        Assert.True(segments[3].Value.Html);
        Assert.Equal("<p>Our <b>new</b> shop</p>", segments[3].Value.Text);
    }

    [Fact]
    public void Excluded_by_switch_component_or_blank_value()
    {
        FieldDefinition[] fields =
        [
            Field("Internal", "text", include: false),
            Field("Slug", "text", "Kentico.Administration.CodeName"),
            Field("Script", "longtext", "Kentico.Administration.CodeEditor"),
            Field("Contact", "text", "Kentico.Administration.Email"),
            Field("Choice", "text", "Kentico.Administration.DropDownSelector"),
            Field("Empty", "text"),
            Field("Spaces", "longtext"),
            Field("Kept", "text", component: null),
        ];
        var values = new Dictionary<string, object>
        {
            ["Internal"] = "x", ["Slug"] = "my-page", ["Script"] = "alert(1)", ["Contact"] = "a@b.ch",
            ["Choice"] = "red", ["Empty"] = null, ["Spaces"] = "  ", ["Kept"] = "Text",
        };

        var segments = TranslatableFields.Segments("", fields, values);

        Assert.Equal(["Kept"], segments.Select(s => s.Key));
    }

    [Theory]
    [InlineData("Startseite", "Home", 100, "Startseite")]
    [InlineData("  Zeile 1\nZeile 2 ", "Home", 100, "Zeile 1 Zeile 2")]
    [InlineData("", "Home", 100, "Home")]
    [InlineData("Ein sehr langer Titel", "x", 10, "Ein sehr")]
    public void Display_name_is_one_line_within_the_limit(string translated, string source, int max, string expected)
        => Assert.Equal(expected, TranslatableFields.DisplayName(translated, source, max));

    [Theory]
    [InlineData("Kurz", 10, false, "Kurz")]
    [InlineData("Deutlich zu lang", 8, false, "Deutlich")]
    [InlineData("<p>Deutlich zu lang</p>", 8, true, "<p>Deutlich zu lang</p>")]
    [InlineData("Ohne Grenze", 0, false, "Ohne Grenze")]
    public void Plain_text_is_cut_to_the_field_size_rich_text_never(string value, int size, bool html, string expected)
        => Assert.Equal(expected, TranslatableFields.FitToSize(value, size, html));
}
