using System;
using System.Linq;
using System.Threading.Tasks;

using CMS;
using CMS.Base;
using CMS.ContentEngine;
using CMS.Core;
using CMS.DataEngine;
using CMS.Helpers;
using CMS.Membership;

using Kentico.Membership;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using SupertextDemo;

[assembly: RegisterModule(typeof(DemoSetupModule))]

namespace SupertextDemo;

/// <summary>
/// Prepares the Supertext demo when the application starts (every start, idempotent):
/// <list type="bullet">
/// <item>the Xperience license key from <c>KENTICO_LICENSE_KEY</c> (when it differs from the stored one),</item>
/// <item>German (Switzerland) and French (Switzerland) as content languages next to Dancing Goat's English and Spanish,</item>
/// <item>the demo accounts from <c>DEMO_ADMIN_*</c> (Administrator) and <c>DEMO_EDITOR_*</c> (Dancing Goat's
/// digital channel manager role, the closest to an editor), created only if they don't exist; existing
/// accounts are never changed, and a password Xperience refuses skips that account with a warning.</item>
/// </list>
/// Names of variables are logged, never their values.
/// </summary>
internal sealed class DemoSetupModule() : Module("SupertextDemo.DemoSetup")
{
    private const string Source = "SupertextDemo";

    protected override void OnInit(ModuleInitParameters parameters)
    {
        base.OnInit(parameters);
        var services = parameters.Services;
        ApplicationEvents.Initialized.Execute += (_, _) => _ = Task.Run(() => SetUpAsync(services));
    }

    private static async Task SetUpAsync(IServiceProvider services)
    {
        var log = services.GetRequiredService<IEventLogService>();
        await Step(log, "license key", () => { EnsureLicenseKey(services, log); return Task.CompletedTask; });
        await Step(log, "languages", () => EnsureLanguagesAsync(services, log));
        using var scope = services.CreateScope();
        await Step(log, "admin account", () => EnsureAccountAsync(scope.ServiceProvider, log, "DEMO_ADMIN", "Administrator"));
        await Step(log, "editor account", () => EnsureAccountAsync(scope.ServiceProvider, log, "DEMO_EDITOR", "DancingGoat.DigitalChannelManager"));
    }

    private static async Task Step(IEventLogService log, string name, Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (Exception e)
        {
            log.LogException(Source, "SETUP", e);
            Console.Error.WriteLine($"supertext-demo: {name} setup failed: {e.Message}");
        }
    }

    private static void EnsureLicenseKey(IServiceProvider services, IEventLogService log)
    {
        var key = Environment.GetEnvironmentVariable("KENTICO_LICENSE_KEY")?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            Console.WriteLine("supertext-demo: KENTICO_LICENSE_KEY is not set; the administration asks for a license key.");
            return;
        }
        var settings = services.GetRequiredService<IInfoProvider<SettingsKeyInfo>>();
        var stored = settings.Get("CMSLicenseKey");
        if (stored is null || stored.KeyValue == key)
        {
            return;
        }
        stored.KeyValue = key;
        settings.Set(stored);
        Console.WriteLine("supertext-demo: license key from KENTICO_LICENSE_KEY stored.");
    }

    private static async Task EnsureLanguagesAsync(IServiceProvider services, IEventLogService log)
    {
        var provider = services.GetRequiredService<IInfoProvider<ContentLanguageInfo>>();
        var all = (await provider.Get().GetEnumerableTypedResultAsync()).ToList();
        var fallback = all.FirstOrDefault(l => l.ContentLanguageIsDefault) ?? all.FirstOrDefault();
        foreach (var (name, displayName, culture) in new[] { ("de", "German (Switzerland)", "de-CH"), ("fr", "French (Switzerland)", "fr-CH") })
        {
            if (all.Any(l => string.Equals(l.ContentLanguageName, name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            provider.Set(new ContentLanguageInfo
            {
                ContentLanguageName = name,
                ContentLanguageDisplayName = displayName,
                ContentLanguageCultureFormat = culture,
                ContentLanguageFallbackContentLanguageID = fallback?.ContentLanguageID ?? 0,
            });
            Console.WriteLine($"supertext-demo: content language {displayName} ({name}) added.");
        }
    }

    private static async Task EnsureAccountAsync(IServiceProvider services, IEventLogService log, string prefix, string roleName)
    {
        var email = Environment.GetEnvironmentVariable(prefix + "_EMAIL")?.Trim();
        var password = Environment.GetEnvironmentVariable(prefix + "_PASSWORD");
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            Console.WriteLine($"supertext-demo: {prefix}_EMAIL or {prefix}_PASSWORD is not set, no account created.");
            return;
        }
        var userManager = services.GetRequiredService<UserManager<AdminApplicationUser>>();
        var existing = await userManager.FindByNameAsync(email) ?? await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            // Existing accounts are never changed; say whether the variable still signs in, so a changed
            // variable or a typo is visible in the log (without logging the password).
            var matches = await userManager.CheckPasswordAsync(existing, password);
            Console.WriteLine($"supertext-demo: {prefix} account exists (user name {prefix}_EMAIL, enabled: {existing.UserEnabled}); {prefix}_PASSWORD " +
                (matches ? "signs in." : "does NOT match its password: the account keeps the password it was created with."));
            return;
        }
        var user = new AdminApplicationUser
        {
            UserName = email,
            Email = email,
            UserEnabled = true,
            UserAdministrationAccess = true,
        };
        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            Console.WriteLine($"supertext-demo: WARNING {prefix} account not created ({string.Join(" ", result.Errors.Select(e => e.Code))}); check {prefix}_PASSWORD against Xperience's password rules.");
            return;
        }
        var role = (await services.GetRequiredService<IInfoProvider<RoleInfo>>().Get()
            .WhereEquals(nameof(RoleInfo.RoleName), roleName).TopN(1).GetEnumerableTypedResultAsync()).FirstOrDefault();
        var created = (await services.GetRequiredService<IInfoProvider<UserInfo>>().Get()
            .WhereEquals(nameof(UserInfo.UserName), email).TopN(1).GetEnumerableTypedResultAsync()).FirstOrDefault();
        if (role is not null && created is not null)
        {
            // Assigning the Administrator role needs an administrator's context; the demo setup has no signed-in user.
            using (new CMSActionContext { UseGlobalAdminContext = true })
            {
                services.GetRequiredService<IInfoProvider<UserRoleInfo>>().Set(new UserRoleInfo { UserID = created.UserID, RoleID = role.RoleID });
            }
        }
        Console.WriteLine($"supertext-demo: {prefix} account created (role {roleName}).");
    }
}
