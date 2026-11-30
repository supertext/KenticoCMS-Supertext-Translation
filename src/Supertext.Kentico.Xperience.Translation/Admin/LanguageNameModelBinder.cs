using Kentico.Xperience.Admin.Base;

namespace Supertext.Kentico.Xperience.Translation.Admin;

/// <summary>The raw URL segment of a page parameter: the content language's code name in Content hub URLs.</summary>
public sealed class LanguageNameModelBinder(string parameterName) : PageModelBinder<string>(parameterName)
{
    public override Task<string> Bind(PageRouteValues routeValues)
    {
        ArgumentNullException.ThrowIfNull(routeValues);
        if (!routeValues.TryGet(parameterName, out var value))
        {
            throw new InvalidOperationException($"Value for '{parameterName}' parameter not found.");
        }
        return Task.FromResult(value);
    }
}
