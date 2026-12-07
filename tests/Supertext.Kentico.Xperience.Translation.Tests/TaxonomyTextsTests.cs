using Supertext.Kentico.Xperience.Translation.Core;
using Xunit;

namespace Supertext.Kentico.Xperience.Translation.Tests;

/// <summary>What the taxonomy's Supertext page sends (docs/USER_GUIDE.md → Translate tags).</summary>
public class TaxonomyTextsTests
{
    private static readonly Guid Coffees = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Bestsellers = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static TaxonomyTexts Source() => new("Product category",
    [
        new TagTexts(Coffees, "Coffees", "Roasted coffee beans"),
        new TagTexts(Bestsellers, "Bestsellers", null),
    ]);

    [Fact]
    public void Without_translations_every_non_blank_text_is_sent()
    {
        var segments = TaxonomyTexts.Segments(Source(), null, overwrite: false);

        Assert.Equal(
            [TaxonomyTexts.TaxonomyTitleKey, TaxonomyTexts.TitleKey(Coffees), TaxonomyTexts.DescriptionKey(Coffees), TaxonomyTexts.TitleKey(Bestsellers)],
            segments.Select(s => s.Key));
        Assert.All(segments, s => Assert.False(s.Value.Html));
        Assert.Equal("Coffees", segments[1].Value.Text);
    }

    [Fact]
    public void Texts_that_already_have_a_translation_are_kept_unless_overwrite_is_on()
    {
        var existing = new TaxonomyTexts("Produktkategorie",
        [
            new TagTexts(Coffees, "Kaffees", " "),
            new TagTexts(Bestsellers, null, null),
        ]);

        var kept = TaxonomyTexts.Segments(Source(), existing, overwrite: false);
        var overwritten = TaxonomyTexts.Segments(Source(), existing, overwrite: true);

        Assert.Equal([TaxonomyTexts.DescriptionKey(Coffees), TaxonomyTexts.TitleKey(Bestsellers)], kept.Select(s => s.Key));
        Assert.Equal(4, overwritten.Count);
    }

    [Fact]
    public void Nothing_is_sent_when_every_text_is_translated()
    {
        var existing = new TaxonomyTexts("Produktkategorie",
        [
            new TagTexts(Coffees, "Kaffees", "Geröstete Kaffeebohnen"),
            new TagTexts(Bestsellers, "Bestseller", null),
        ]);

        Assert.Empty(TaxonomyTexts.Segments(Source(), existing, overwrite: false));
    }

    [Fact]
    public void Titles_become_one_line_of_at_most_200_characters()
    {
        Assert.Equal("Kaffee Bohnen", TaxonomyTexts.FitTitle(" Kaffee\nBohnen "));
        Assert.Null(TaxonomyTexts.FitTitle("  "));
        var longTitle = string.Join(' ', Enumerable.Repeat("Kaffeebohnen", 30));
        var fitted = TaxonomyTexts.FitTitle(longTitle);
        Assert.True(fitted.Length <= TaxonomyTexts.TitleMaxLength);
        Assert.EndsWith("Kaffeebohnen", fitted);
    }

    [Fact]
    public void Keys_are_stable_per_tag()
    {
        Assert.Equal("tag.11111111111111111111111111111111.title", TaxonomyTexts.TitleKey(Coffees));
        Assert.Equal("tag.11111111111111111111111111111111.description", TaxonomyTexts.DescriptionKey(Coffees));
    }
}
