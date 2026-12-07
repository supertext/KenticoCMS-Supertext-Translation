using System.Text;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Sdk.Files;
using Supertext.Kentico.Xperience.Translation.Sdk.V1;
using Xunit;

namespace Supertext.Kentico.Xperience.Translation.Tests;

/// <summary>Reviewed translation without Xperience (docs/DEVELOPER.md → Reviewed translation).</summary>
public class ReviewLogicTests
{
    [Fact]
    public void Quotes_are_summed_and_the_latest_language_sets_the_due_date()
    {
        var now = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);
        var quote = ReviewLogic.Combine(
        [
            new ReviewTargetQuote("de", "German", 40.10, "CHF", 120, 3600, "Verification"),
            new ReviewTargetQuote("fr", "French", 42.255, "CHF", 120, 7200, "Verification"),
        ], now);

        Assert.Equal(82.36, quote.Total);
        Assert.Equal("CHF", quote.Currency);
        Assert.Equal(240, quote.Words);
        Assert.Equal(now.AddHours(2), quote.Due);
    }

    [Fact]
    public void The_price_is_the_first_currency_rounded()
    {
        Assert.Equal((12.35, "CHF"), ReviewLogic.PriceOf(new Dictionary<string, double> { ["chf"] = 12.345 }));
        Assert.Equal((0, ""), ReviewLogic.PriceOf(new Dictionary<string, double>()));
        Assert.Equal("CHF 1,234.50", ReviewLogic.FormatPrice(1234.5, "CHF"));
    }

    [Theory]
    [InlineData("https://www.example.com", true)]
    [InlineData("https://kentico-cms-production.up.railway.app/", true)]
    [InlineData("https://8.8.8.8", true)]
    [InlineData("http://www.example.com", false)]
    [InlineData("https://localhost:5001", false)]
    [InlineData("https://intranet", false)]
    [InlineData("https://site.local", false)]
    [InlineData("https://site.test", false)]
    [InlineData("https://10.1.2.3", false)]
    [InlineData("https://192.168.1.5", false)]
    [InlineData("https://172.20.0.1", false)]
    [InlineData("https://[::1]", false)]
    [InlineData("not a url", false)]
    public void Webhooks_only_for_public_https_addresses(string url, bool expected)
        => Assert.Equal(expected, ReviewLogic.IsPublicUrl(url));

    [Fact]
    public void The_webhook_address_is_under_the_site()
    {
        Assert.Equal("https://example.com/supertext/reviews/webhook", ReviewLogic.WebhookUrl("https://example.com/"));
        Assert.Equal("https://example.com/cms/supertext/reviews/webhook", ReviewLogic.WebhookUrl("https://example.com/cms"));
    }

    [Fact]
    public void A_blank_briefing_means_verification_and_long_ones_are_cut()
    {
        Assert.Null(ReviewLogic.Briefing("  "));
        Assert.Equal("Formal, for doctors.", ReviewLogic.Briefing(" Formal, for doctors. "));
        Assert.Equal(ReviewLogic.MaxBriefingLength, ReviewLogic.Briefing(new string('x', 3000)).Length);
    }

    [Fact]
    public void The_signature_ignores_order_and_case_but_not_the_service()
    {
        var a = ReviewLogic.Signature([3, 1, 1], "en", ["fr", "DE"], optimisation: false);
        Assert.Equal(a, ReviewLogic.Signature([1, 3], "EN", ["de", "fr"], optimisation: false));
        Assert.NotEqual(a, ReviewLogic.Signature([1, 3], "en", ["de", "fr"], optimisation: true));
        Assert.NotEqual(a, ReviewLogic.Signature([1], "en", ["de", "fr"], optimisation: false));
    }

    [Fact]
    public void The_key_tag_never_shows_the_key()
    {
        var tag = ReviewLogic.KeyTag("st_live_secret");
        Assert.Equal(16, tag.Length);
        Assert.DoesNotContain("secret", tag);
        Assert.Equal(tag, ReviewLogic.KeyTag("st_live_secret"));
        Assert.Equal(string.Empty, ReviewLogic.KeyTag(""));
    }

    [Fact]
    public void One_file_holds_several_items_and_each_gets_only_its_own_texts()
    {
        var order = Guid.Parse("0f7c8b2e-1111-4a2b-9c3d-123456789abc");
        List<KeyValuePair<string, Segment>> coffee =
        [
            new("__displayName", new Segment("Ethiopian coffee")),
            new("Description", new Segment("<p>Fruity and <strong>bright</strong>.</p>", Html: true)),
        ];
        List<KeyValuePair<string, Segment>> grinder = [new("Title", new Segment("Hand grinder"))];
        var file = ReviewLogic.ExportFile(order, "en", "de", "en", "de-CH",
            ReviewLogic.ItemSegments(12, coffee).Concat(ReviewLogic.ItemSegments(13, grinder)));
        var html = Encoding.UTF8.GetString(file);
        Assert.Contains("12.Description", html);
        Assert.Contains("13.Title", html);

        // The linguist's delivery: the same file with the texts translated.
        var delivered = Encoding.UTF8.GetBytes(html
            .Replace("Ethiopian coffee", "Äthiopischer Kaffee")
            .Replace("Fruity and <strong>bright</strong>.", "Fruchtig und <strong>hell</strong>.")
            .Replace("Hand grinder", "Handmühle"));
        var read = ReviewLogic.ReadFile(delivered, ReviewLogic.Reference(order, "en", "de"));

        var (coffeeTexts, coffeeLeftOut) = ReviewLogic.ImportItem(read, 12, coffee);
        Assert.Equal(0, coffeeLeftOut);
        Assert.Equal("Äthiopischer Kaffee", coffeeTexts["__displayName"]);
        Assert.Contains("<strong>hell</strong>", coffeeTexts["Description"]);
        Assert.DoesNotContain("Title", coffeeTexts.Keys);

        var (grinderTexts, _) = ReviewLogic.ImportItem(read, 13, grinder);
        Assert.Equal("Handmühle", Assert.Single(grinderTexts).Value);
    }

    [Fact]
    public void Another_order_or_language_is_refused()
    {
        var order = Guid.NewGuid();
        var file = ReviewLogic.ExportFile(order, "en", "de", "en", "de-CH", ReviewLogic.ItemSegments(1, [new("Title", new Segment("Hello"))]));

        Assert.Throws<TranslationFileException>(() => ReviewLogic.ReadFile(file, ReviewLogic.Reference(order, "en", "fr")));
        Assert.Throws<TranslationFileException>(() => ReviewLogic.ReadFile(file, ReviewLogic.Reference(Guid.NewGuid(), "en", "de")));
    }
}
