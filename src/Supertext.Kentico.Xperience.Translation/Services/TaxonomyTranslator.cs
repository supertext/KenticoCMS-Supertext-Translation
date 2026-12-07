using CMS.ContentEngine;
using CMS.Core;
using CMS.DataEngine;
using Supertext.Kentico.Xperience.Translation.Core;

namespace Supertext.Kentico.Xperience.Translation.Services;

/// <summary>What happened to one target language of a taxonomy.</summary>
public enum TaxonomyOutcome
{
    /// <summary>Texts were translated and saved.</summary>
    Translated,

    /// <summary>Every text already had a translation and overwriting wasn't chosen.</summary>
    UpToDate,

    /// <summary>Supertext couldn't translate (see <see cref="TaxonomyLanguageResult.Message"/>).</summary>
    Failed,

    /// <summary>The translation came back but Xperience didn't save it.</summary>
    NotSaved,
}

/// <summary>The result for one target language of a taxonomy.</summary>
/// <param name="Language">The target language's display name.</param>
/// <param name="Outcome">What happened.</param>
/// <param name="Texts">How many texts were translated.</param>
/// <param name="Message">For <see cref="TaxonomyOutcome.Failed"/>: why.</param>
/// <param name="Shortened">How many titles were cut to 200 characters.</param>
public sealed record TaxonomyLanguageResult(string Language, TaxonomyOutcome Outcome, int Texts = 0, Message Message = null, int Shortened = 0);

/// <summary>
/// Translates a taxonomy's title and its tags' titles and descriptions with Supertext. Xperience keeps these in
/// the default content language (<c>TaxonomyTitle</c>, <c>TagTitle</c>, <c>TagDescription</c>) and the other
/// languages in the objects' metadata (<see cref="TaxonomyMetadata"/>, <see cref="TagMetadata"/>, keyed by
/// <c>ContentLanguageGUID</c>), which is what the tag edit form writes too. Tags have no drafts or workflow, so the
/// translations are saved at once. Per language, one request with every text still to translate.
/// </summary>
public sealed class TaxonomyTranslator(
    SettingsStore store,
    ContentLanguages languages,
    SupertextReporting reporting,
    IInfoProvider<TaxonomyInfo> taxonomyProvider,
    IInfoProvider<TagInfo> tagProvider,
    IInfoProvider<ContentLanguageInfo> languageInfoProvider,
    IEventLogService eventLog)
{
    /// <summary>The taxonomy's texts in the default language and its tags, in tree order.</summary>
    public async Task<(TaxonomyInfo Taxonomy, List<TagInfo> Tags)> LoadAsync(int taxonomyId, CancellationToken cancellationToken = default)
    {
        var taxonomy = await taxonomyProvider.GetAsync(taxonomyId, cancellationToken);
        if (taxonomy is null)
        {
            return (null, []);
        }
        var tags = (await tagProvider.Get()
                .WhereEquals(nameof(TagInfo.TagTaxonomyID), taxonomyId)
                .OrderBy(nameof(TagInfo.TagParentID), nameof(TagInfo.TagOrder))
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .ToList();
        return (taxonomy, tags);
    }

    /// <summary>The code names of the non-default languages in which at least one tag (or the taxonomy) has no title yet.</summary>
    public async Task<IReadOnlyList<string>> LanguagesMissingTitlesAsync(int taxonomyId, CancellationToken cancellationToken = default)
    {
        var (taxonomy, tags) = await LoadAsync(taxonomyId, cancellationToken);
        if (taxonomy is null)
        {
            return [];
        }
        var guids = await LanguageGuidsAsync(cancellationToken);
        var missing = new List<string>();
        foreach (var language in (await languages.AllAsync(cancellationToken)).Where(l => !l.IsDefault))
        {
            if (!guids.TryGetValue(language.Id, out var guid))
            {
                continue;
            }
            var texts = TextsIn(taxonomy, tags, guid);
            if (string.IsNullOrWhiteSpace(texts.Title) || texts.Tags.Any(t => string.IsNullOrWhiteSpace(t.Title)))
            {
                missing.Add(language.Language.Name);
            }
        }
        return missing;
    }

    /// <summary>Translates the taxonomy into the given languages (code names; the default language is skipped).</summary>
    /// <exception cref="TranslationRequestException">No taxonomy, no default language, or no texts.</exception>
    public async Task<IReadOnlyList<TaxonomyLanguageResult>> TranslateAsync(int taxonomyId, IReadOnlyList<string> targetLanguages, bool overwrite, CancellationToken cancellationToken = default)
    {
        var (taxonomy, tags) = await LoadAsync(taxonomyId, cancellationToken);
        var all = await languages.AllAsync(cancellationToken);
        var source = all.FirstOrDefault(l => l.IsDefault);
        if (taxonomy is null || source is null)
        {
            throw new TranslationRequestException(new Message("supertext.taxonomy.notfound"));
        }
        var sourceTexts = new TaxonomyTexts(taxonomy.TaxonomyTitle, tags.Select(t => new TagTexts(t.TagGUID, t.TagTitle, t.TagDescription)).ToList());
        if (TaxonomyTexts.Segments(sourceTexts, null, overwrite: true).Count == 0)
        {
            throw new TranslationRequestException(new Message("supertext.taxonomy.notranslatable"));
        }

        var guids = await LanguageGuidsAsync(cancellationToken);
        reporting.OnRequest();
        var settings = store.Load();
        var client = SupertextApi.CreateClient(store.Connection(settings));
        var results = new List<TaxonomyLanguageResult>();
        foreach (var targetName in targetLanguages.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = all.FirstOrDefault(l => string.Equals(l.Language.Name, targetName, StringComparison.OrdinalIgnoreCase));
            if (target is null || target.IsDefault || !guids.TryGetValue(target.Id, out var targetGuid))
            {
                continue;
            }
            var segments = TaxonomyTexts.Segments(sourceTexts, TextsIn(taxonomy, tags, targetGuid), overwrite);
            if (segments.Count == 0)
            {
                results.Add(new TaxonomyLanguageResult(target.Language.DisplayName, TaxonomyOutcome.UpToDate));
                continue;
            }

            IReadOnlyDictionary<string, string> translated;
            try
            {
                translated = await SupertextApi.TranslateAsync(
                    client,
                    segments,
                    Core.LanguageMapping.Source(source.Language, settings.LanguageMapping),
                    Core.LanguageMapping.Target(target.Language, settings.LanguageMapping),
                    settings.PolitenessOrDefault,
                    cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                if (SupertextApi.ErrorCode(e) == "authentication_failure")
                {
                    reporting.AuthenticationFailed(SupertextApi.HttpStatus(e));
                }
                if (SupertextApi.ErrorCode(e) is null)
                {
                    eventLog.LogException(nameof(TaxonomyTranslator), "TRANSLATE", e);
                }
                results.Add(new TaxonomyLanguageResult(target.Language.DisplayName, TaxonomyOutcome.Failed, Message: Messages.ForError(e, target.Language.DisplayName)));
                continue;
            }

            var shortened = 0;
            string Title(string key)
            {
                if (!translated.TryGetValue(key, out var value))
                {
                    return null;
                }
                var fitted = TaxonomyTexts.FitTitle(value);
                if (fitted is not null && fitted.Length < value.Trim().Length)
                {
                    shortened++;
                }
                return fitted;
            }

            try
            {
                var taxonomyTitle = Title(TaxonomyTexts.TaxonomyTitleKey);
                if (taxonomyTitle is not null)
                {
                    var metadata = TaxonomyMetadataOf(taxonomy);
                    metadata.Translations[targetGuid] = new TaxonomyTranslation { Title = taxonomyTitle };
                    taxonomy.TaxonomyMetadata = metadata.Serialize();
                    taxonomyProvider.Set(taxonomy);
                }
                foreach (var tag in tags)
                {
                    var title = Title(TaxonomyTexts.TitleKey(tag.TagGUID));
                    var description = translated.TryGetValue(TaxonomyTexts.DescriptionKey(tag.TagGUID), out var d) && !string.IsNullOrWhiteSpace(d) ? d.Trim() : null;
                    if (title is null && description is null)
                    {
                        continue;
                    }
                    var metadata = TagMetadataOf(tag);
                    metadata.Translations.TryGetValue(targetGuid, out var translation);
                    translation ??= new TagTranslation();
                    translation.Title = title ?? translation.Title;
                    translation.Description = description ?? translation.Description;
                    metadata.Translations[targetGuid] = translation;
                    tag.TagMetadata = metadata.Serialize();
                    tagProvider.Set(tag);
                }
                results.Add(new TaxonomyLanguageResult(target.Language.DisplayName, TaxonomyOutcome.Translated, segments.Count, Shortened: shortened));
            }
            catch (Exception e)
            {
                eventLog.LogException(nameof(TaxonomyTranslator), "SAVE", e);
                results.Add(new TaxonomyLanguageResult(target.Language.DisplayName, TaxonomyOutcome.NotSaved));
            }
        }
        return results;
    }

    private async Task<Dictionary<int, Guid>> LanguageGuidsAsync(CancellationToken cancellationToken)
        => (await languageInfoProvider.Get()
                .Columns(nameof(ContentLanguageInfo.ContentLanguageID), nameof(ContentLanguageInfo.ContentLanguageGUID))
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .ToDictionary(l => l.ContentLanguageID, l => l.ContentLanguageGUID);

    /// <summary>The taxonomy's and tags' current translations into one language.</summary>
    private static TaxonomyTexts TextsIn(TaxonomyInfo taxonomy, IEnumerable<TagInfo> tags, Guid language)
    {
        TaxonomyMetadataOf(taxonomy).Translations.TryGetValue(language, out var taxonomyTranslation);
        return new TaxonomyTexts(
            taxonomyTranslation?.Title,
            tags.Select(t =>
            {
                TagMetadataOf(t).Translations.TryGetValue(language, out var translation);
                return new TagTexts(t.TagGUID, translation?.Title, translation?.Description);
            }).ToList());
    }

    private static TaxonomyMetadata TaxonomyMetadataOf(TaxonomyInfo taxonomy)
    {
        var metadata = (string.IsNullOrWhiteSpace(taxonomy.TaxonomyMetadata) ? null : TaxonomyMetadata.Deserialize(taxonomy.TaxonomyMetadata)) ?? new TaxonomyMetadata();
        metadata.Translations ??= [];
        return metadata;
    }

    private static TagMetadata TagMetadataOf(TagInfo tag)
    {
        var metadata = (string.IsNullOrWhiteSpace(tag.TagMetadata) ? null : TagMetadata.Deserialize(tag.TagMetadata)) ?? new TagMetadata();
        metadata.Translations ??= [];
        return metadata;
    }
}
