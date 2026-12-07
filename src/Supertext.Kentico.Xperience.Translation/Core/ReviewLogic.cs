using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Supertext.Kentico.Xperience.Translation.Sdk.Files;
using Supertext.Kentico.Xperience.Translation.Sdk.V1;
using V2 = Supertext.Kentico.Xperience.Translation.Sdk.V2;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>What one target language of a reviewed translation would cost.</summary>
/// <param name="Language">The target language's code name in Xperience.</param>
/// <param name="DisplayName">Its display name.</param>
/// <param name="Price">The price in <paramref name="Currency"/>.</param>
/// <param name="Currency">The workspace's currency.</param>
/// <param name="Words">Words counted by Supertext.</param>
/// <param name="Seconds">Supertext's estimated duration.</param>
/// <param name="ServiceLabel">Supertext's name of the service (Verification or Optimisation).</param>
public sealed record ReviewTargetQuote(string Language, string DisplayName, double Price, string Currency, int Words, int Seconds, string ServiceLabel);

/// <summary>A quote for several target languages, as shown before ordering.</summary>
/// <param name="Targets">One entry per language.</param>
/// <param name="Total">The sum of the prices.</param>
/// <param name="Currency">The workspace's currency.</param>
/// <param name="Words">The sum of the words.</param>
/// <param name="Due">When the last language is expected (UTC).</param>
public sealed record ReviewQuote(IReadOnlyList<ReviewTargetQuote> Targets, double Total, string Currency, int Words, DateTime Due);

/// <summary>
/// The parts of a reviewed translation (Supertext's "fused" file service on API v2: an AI translation checked by a
/// Supertext linguist) that don't need Xperience. See docs/DEVELOPER.md → Reviewed translation.
/// </summary>
public static class ReviewLogic
{
    /// <summary>The webhook's path under the site's address.</summary>
    public const string WebhookPath = "supertext/reviews/webhook";

    /// <summary>The events the webhook subscribes to.</summary>
    public static readonly IReadOnlyList<string> WebhookEvents = [V2.WebhookEventTypes.FusedFileCompleted, V2.WebhookEventTypes.FusedFileFailed];

    /// <summary>A briefing is at most this long (Supertext's limit for the linguist's instructions).</summary>
    public const int MaxBriefingLength = 2000;

    /// <summary>The briefing as Supertext takes it: null when blank (Verification), at most <see cref="MaxBriefingLength"/> characters.</summary>
    public static string Briefing(string briefing)
    {
        var text = (briefing ?? string.Empty).Trim();
        return text.Length == 0 ? null : text.Length > MaxBriefingLength ? text[..MaxBriefingLength] : text;
    }

    /// <summary>Combines per-language quotes; <paramref name="now"/> is the order time (UTC).</summary>
    public static ReviewQuote Combine(IReadOnlyList<ReviewTargetQuote> targets, DateTime now)
    {
        var total = Money(targets.Sum(t => t.Price));
        var seconds = targets.Count == 0 ? 0 : targets.Max(t => Math.Max(0, t.Seconds));
        return new ReviewQuote(targets, total, targets.FirstOrDefault()?.Currency ?? string.Empty, targets.Sum(t => t.Words), now.AddSeconds(seconds));
    }

    /// <summary>
    /// The price of a quote: Supertext returns one entry per currency of the workspace (normally one). The first entry
    /// in a stable order (the workspace's currency comes first when there is one).
    /// </summary>
    public static (double Price, string Currency) PriceOf(IReadOnlyDictionary<string, double> prices)
    {
        if (prices is null || prices.Count == 0)
        {
            return (0, string.Empty);
        }
        var first = prices.First();
        return (Money(first.Value), first.Key.ToUpperInvariant());
    }

    /// <summary>An amount rounded to cents the commercial way (12.345 → 12.35).</summary>
    public static double Money(double amount) => (double)Math.Round((decimal)amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>Formats a price for the UI: <c>CHF 123.40</c>.</summary>
    public static string FormatPrice(double price, string currency)
        => (string.IsNullOrEmpty(currency) ? string.Empty : currency + " ") + price.ToString("N2", CultureInfo.InvariantCulture);

    /// <summary>
    /// Whether Supertext can call an address: https, a host name with a dot or a public IP, and none of the names that
    /// only exist locally (<c>localhost</c>, <c>.local</c>, <c>.test</c>, <c>.internal</c> …). Only then is a webhook
    /// registered; otherwise editors fetch deliveries with <b>Update status</b>.
    /// </summary>
    public static bool IsPublicUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }
        var host = uri.Host.Trim('[', ']').ToLowerInvariant();
        if (host.Length == 0 || host == "localhost")
        {
            return false;
        }
        if (IPAddress.TryParse(host, out var ip))
        {
            return IsPublicIp(ip);
        }
        if (!host.Contains('.'))
        {
            return false;
        }
        string[] local = [".localhost", ".local", ".test", ".internal", ".lan", ".home.arpa", ".example", ".invalid"];
        return !local.Any(s => host.EndsWith(s, StringComparison.Ordinal));
    }

    private static bool IsPublicIp(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip))
        {
            return false;
        }
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal || ip.Equals(IPAddress.IPv6None) || ip.Equals(IPAddress.IPv6Any));
        }
        var b = ip.GetAddressBytes();
        return !(b[0] == 10 || b[0] == 0 || b[0] >= 224
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 100 && b[1] >= 64 && b[1] <= 127));
    }

    /// <summary>The webhook's address under a site address (<c>https://example.com/</c> → <c>…/supertext/reviews/webhook</c>).</summary>
    public static string WebhookUrl(string siteUrl) => siteUrl.TrimEnd('/') + "/" + WebhookPath;

    /// <summary>A short, non-reversible tag of an API key, to notice that the key changed (never the key itself).</summary>
    public static string KeyTag(string apiKey)
        => string.IsNullOrEmpty(apiKey) ? string.Empty
            : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(apiKey)))[..16].ToLowerInvariant();

    /// <summary>At most this many items go into one order.</summary>
    public const int MaxItems = 50;

    /// <summary>The order reference written into the file: <c>supertext-order:&lt;guid&gt;:en:de</c>.</summary>
    public static string Reference(Guid order, string sourceLanguage, string targetLanguage)
        => string.Create(CultureInfo.InvariantCulture, $"supertext-order:{order:N}:{sourceLanguage}:{targetLanguage}");

    /// <summary>An item's segment key in an order's file: the item id, a dot, the package's key (<c>12.Title</c>).</summary>
    public static string ItemKey(int contentItemId, string key) => string.Create(CultureInfo.InvariantCulture, $"{contentItemId}.{key}");

    /// <summary>An item's segments with their keys prefixed by the item id (<see cref="ItemKey"/>).</summary>
    public static List<FileSegment> ItemSegments(int contentItemId, IReadOnlyList<KeyValuePair<string, Segment>> segments)
        => segments.Select(s => new FileSegment(ItemKey(contentItemId, s.Key), s.Value.Text, s.Value.Html)).ToList();

    /// <summary>
    /// The file sent to Supertext for one target language: the texts of every item of the order as the SDK's HTML
    /// translation file (keys prefixed with the item id, so one file can hold several items).
    /// </summary>
    public static byte[] ExportFile(Guid order, string sourceLanguage, string targetLanguage, string sourceCode, string targetCode, IEnumerable<FileSegment> segments)
    {
        var job = new FileJob(PackageVersion.RepositoryName, Reference(order, sourceLanguage, targetLanguage), sourceCode, targetCode, segments.ToList());
        return System.Text.Encoding.UTF8.GetBytes(TranslationFiles.ExportHtml(job));
    }

    /// <summary>The file name sent to Supertext (shown to the linguist).</summary>
    public static string FileName(Guid order, string targetLanguage)
        => string.Create(CultureInfo.InvariantCulture, $"xperience-{order.ToString("N")[..8]}-{targetLanguage}.html");

    /// <summary>The delivered file for an order, or an error if it's another order's or language's file.</summary>
    /// <exception cref="TranslationFileException">Not a translation file, or not this order's.</exception>
    public static TranslationFile ReadFile(byte[] content, string expectedReference)
        => TranslationFiles.Read(System.Text.Encoding.UTF8.GetString(content))
            .FirstOrDefault(f => string.Equals(f.Reference, expectedReference, StringComparison.Ordinal))
            ?? throw new TranslationFileException(TranslationFileErrorCodes.MissingMetadata, "the file belongs to another order or language");

    /// <summary>
    /// One item's translations from a delivered file: translated texts (<c>ok</c>, and <c>source_changed</c> as the
    /// editor ordered them) by the package's own key, and how many texts were left out (markup the source doesn't have,
    /// missing or untranslated). Keys of other items in the file are ignored.
    /// </summary>
    public static (IReadOnlyDictionary<string, string> Texts, int LeftOut) ImportItem(TranslationFile file, int contentItemId, IReadOnlyList<KeyValuePair<string, Segment>> currentSegments)
    {
        var prefix = ItemKey(contentItemId, string.Empty);
        var imported = TranslationFiles.ImportTranslations(file, ItemSegments(contentItemId, currentSegments));
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var leftOut = 0;
        foreach (var segment in imported)
        {
            if ((segment.Status == ImportStatuses.Ok || segment.Status == ImportStatuses.SourceChanged) && !string.IsNullOrWhiteSpace(segment.Text))
            {
                texts[segment.Key[prefix.Length..]] = segment.Text;
            }
            else
            {
                leftOut++;
            }
        }
        return (texts, leftOut);
    }

    /// <summary>
    /// What identifies a quote for the "click again to order" step: the same items, languages, service and briefing
    /// presence (the price depends on whether there is a briefing, not on its text).
    /// </summary>
    public static string Signature(IEnumerable<int> items, string sourceLanguage, IEnumerable<string> targets, bool optimisation)
        => string.Join(",", items.Distinct().Order()) + "|" + sourceLanguage.ToLowerInvariant() + "|"
            + string.Join(",", targets.Select(t => t.ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal)) + "|" + (optimisation ? "o" : "v");
}
