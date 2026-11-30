using CMS.ContentEngine;
using CMS.DataEngine;
using Supertext.Kentico.Xperience.Translation.Core;

namespace Supertext.Kentico.Xperience.Translation.Services;

/// <summary>An Xperience content language with its database id.</summary>
public sealed record ContentLanguageEntry(int Id, ContentLanguage Language, bool IsDefault);

/// <summary>The site's content languages (Configuration → Languages), as the translation sees them.</summary>
public sealed class ContentLanguages(IInfoProvider<ContentLanguageInfo> languageProvider)
{
    /// <summary>All content languages, the default language first, then by display name.</summary>
    public async Task<IReadOnlyList<ContentLanguageEntry>> AllAsync(CancellationToken cancellationToken = default)
    {
        var infos = await languageProvider.Get().GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
        return infos
            .Select(ToEntry)
            .OrderByDescending(l => l.IsDefault)
            .ThenBy(l => l.Language.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>One language by its code name, or null.</summary>
    public async Task<ContentLanguageEntry> ByNameAsync(string name, CancellationToken cancellationToken = default)
        => (await AllAsync(cancellationToken)).FirstOrDefault(l => string.Equals(l.Language.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>One language by its id, or null.</summary>
    public async Task<ContentLanguageEntry> ByIdAsync(int id, CancellationToken cancellationToken = default)
        => (await AllAsync(cancellationToken)).FirstOrDefault(l => l.Id == id);

    private static ContentLanguageEntry ToEntry(ContentLanguageInfo info)
        => new(
            info.ContentLanguageID,
            new ContentLanguage(info.ContentLanguageName, info.ContentLanguageCultureFormat, string.IsNullOrWhiteSpace(info.ContentLanguageDisplayName) ? info.ContentLanguageName : info.ContentLanguageDisplayName),
            info.ContentLanguageIsDefault);
}
