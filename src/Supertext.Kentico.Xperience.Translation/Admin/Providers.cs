using CMS.Core;
using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Services;

namespace Supertext.Kentico.Xperience.Translation.Admin;

/// <summary>The form of address: Supertext's default, formal or informal.</summary>
public sealed class PolitenessOptionsProvider(ILocalizationService localization) : IDropDownOptionsProvider
{
    public Task<IEnumerable<DropDownOptionItem>> GetOptionItems()
        => Task.FromResult<IEnumerable<DropDownOptionItem>>(
        [
            new() { Value = "default", Text = localization.GetString("supertext.settings.politeness.default") },
            new() { Value = "more", Text = localization.GetString("supertext.settings.politeness.more") },
            new() { Value = "less", Text = localization.GetString("supertext.settings.politeness.less") },
        ]);
}

/// <summary>Supertext's target languages by English name, with the code next to it; the first option means "use the suggestion".</summary>
public sealed class SupertextTargetOptionsProvider(ILocalizationService localization) : IDropDownOptionsProvider
{
    public Task<IEnumerable<DropDownOptionItem>> GetOptionItems()
    {
        var items = new List<DropDownOptionItem>
        {
            new() { Value = string.Empty, Text = localization.GetString("supertext.languages.target.suggested") },
        };
        items.AddRange(LanguageMapping.TargetOptions.Select(t => new DropDownOptionItem { Value = t.Code, Text = $"{t.Name} ({t.Code})" }));
        return Task.FromResult<IEnumerable<DropDownOptionItem>>(items);
    }
}

/// <summary>The site's content languages, for the <b>Into</b> selector of the Supertext tab.</summary>
public sealed class TargetLanguagesProvider(ContentLanguages languages) : IGeneralSelectorDataProvider
{
    public async Task<PagedSelectListItems<string>> GetItemsAsync(string searchTerm, int pageIndex, CancellationToken cancellationToken)
    {
        var all = (await languages.AllAsync(cancellationToken))
            .Where(l => string.IsNullOrEmpty(searchTerm)
                || l.Language.DisplayName.Contains(searchTerm, StringComparison.CurrentCultureIgnoreCase)
                || l.Language.Name.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
            .Select(Item)
            .ToList();
        return new PagedSelectListItems<string> { Items = all, NextPageAvailable = false };
    }

    public async Task<IEnumerable<ObjectSelectorListItem<string>>> GetSelectedItemsAsync(IEnumerable<string> selectedValues, CancellationToken cancellationToken)
    {
        var all = await languages.AllAsync(cancellationToken);
        return (selectedValues ?? [])
            .Select(v => all.FirstOrDefault(l => string.Equals(l.Language.Name, v, StringComparison.OrdinalIgnoreCase)))
            .Where(l => l is not null)
            .Select(Item)
            .ToList();
    }

    private static ObjectSelectorListItem<string> Item(ContentLanguageEntry entry)
        => new() { Value = entry.Language.Name, Text = entry.Language.DisplayName, IsValid = true };
}

/// <summary>The content languages other than the default language, for a taxonomy's Supertext page (tags are translated from the default language).</summary>
public sealed class NonDefaultLanguagesProvider(ContentLanguages languages) : IGeneralSelectorDataProvider
{
    public async Task<PagedSelectListItems<string>> GetItemsAsync(string searchTerm, int pageIndex, CancellationToken cancellationToken)
    {
        var items = (await languages.AllAsync(cancellationToken))
            .Where(l => !l.IsDefault)
            .Where(l => string.IsNullOrEmpty(searchTerm)
                || l.Language.DisplayName.Contains(searchTerm, StringComparison.CurrentCultureIgnoreCase)
                || l.Language.Name.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
            .Select(Item)
            .ToList();
        return new PagedSelectListItems<string> { Items = items, NextPageAvailable = false };
    }

    public async Task<IEnumerable<ObjectSelectorListItem<string>>> GetSelectedItemsAsync(IEnumerable<string> selectedValues, CancellationToken cancellationToken)
    {
        var all = await languages.AllAsync(cancellationToken);
        return (selectedValues ?? [])
            .Select(v => all.FirstOrDefault(l => !l.IsDefault && string.Equals(l.Language.Name, v, StringComparison.OrdinalIgnoreCase)))
            .Where(l => l is not null)
            .Select(Item)
            .ToList();
    }

    private static ObjectSelectorListItem<string> Item(ContentLanguageEntry entry)
        => new() { Value = entry.Language.Name, Text = entry.Language.DisplayName, IsValid = true };
}
