using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Supertext.Kentico.Xperience.Translation.Services;

namespace Supertext.Kentico.Xperience.Translation;

/// <summary>Service registration. The package's module calls it on start; calling it again is harmless.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Adds the Supertext Translation services (settings, translation, version reports).</summary>
    public static IServiceCollection AddSupertextTranslation(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddDataProtection();
        services.TryAddSingleton<SettingsStore>();
        services.TryAddSingleton<ContentLanguages>();
        services.TryAddSingleton<SupertextReporting>();
        services.TryAddScoped<ContentTranslator>();
        services.TryAddScoped<TaxonomyTranslator>();
        services.TryAddScoped<Reviews.ReviewService>();
        services.TryAddScoped<Admin.ItemAccess>();
        services.TryAddScoped<Admin.ReviewOrderFlow>();
        services.TryAddSingleton<Reviews.ReviewsInstaller>();
        services.AddMemoryCache();
        return services;
    }
}
