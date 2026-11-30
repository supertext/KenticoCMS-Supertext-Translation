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
        var users = services.GetRequiredService<IInfoProvider<UserInfo>>();
        var existing = (await users.Get().Where(w => w.WhereEquals(nameof(UserInfo.UserName), email).Or().WhereEquals(nameof(UserInfo.Email), email))
            .TopN(1).GetEnumerableTypedResultAsync()).FirstOrDefault();

        // UserManager.CreateAsync doesn't create a usable account in Xperience: it invites the user (disabled,
        // pending registration, random password, waiting for the invitation email). So the account is saved
        // directly, enabled, with the password hashed by Xperience's own password hasher. An account still
        // pending registration is one such invitation (the demo's earlier setup made those) and is completed;
        // any other existing account is never changed.
        if (existing is not null && !existing.UserIsPendingRegistration)
        {
            var matches = await userManager.CheckPasswordAsync(new AdminApplicationUser(existing), password);
            Console.WriteLine($"supertext-demo: {prefix} account exists (user name {existing.UserName}); {prefix}_PASSWORD " +
                (matches ? "signs in." : "does NOT match its password: the account keeps the password it was created with."));
            return;
        }

        var user = existing is null ? new AdminApplicationUser { UserName = email, Email = email } : new AdminApplicationUser(existing);
        var errors = new System.Collections.Generic.List<string>();
        foreach (var validator in userManager.PasswordValidators)
        {
            var check = await validator.ValidateAsync(userManager, user, password);
            errors.AddRange(check.Errors.Select(e => e.Code));
        }
        if (errors.Count > 0)
        {
            Console.WriteLine($"supertext-demo: WARNING {prefix} account not created ({string.Join(" ", errors.Distinct())}); check {prefix}_PASSWORD against Xperience's password rules.");
            return;
        }

        var info = existing ?? new UserInfo { UserName = email, Email = email };
        info.UserEnabled = true;
        info.UserIsPendingRegistration = false;
        info.UserAdministrationAccess = true;
        info.UserIsExternal = false;
        info.SetValue("UserPassword", userManager.PasswordHasher.HashPassword(user, password));
        info.UserPasswordLastChanged = DateTime.Now;
        info.UserSecurityStamp = Guid.NewGuid().ToString();
        // Saving a user with administration access needs an administrator's context; the setup has no signed-in user.
        using (new CMSActionContext { UseGlobalAdminContext = true })
        {
            users.Set(info);
        }

        var role = (await services.GetRequiredService<IInfoProvider<RoleInfo>>().Get()
            .WhereEquals(nameof(RoleInfo.RoleName), roleName).TopN(1).GetEnumerableTypedResultAsync()).FirstOrDefault();
        if (role is not null)
        {
            var userRoles = services.GetRequiredService<IInfoProvider<UserRoleInfo>>();
            var hasRole = userRoles.Get().WhereEquals(nameof(UserRoleInfo.UserID), info.UserID).WhereEquals(nameof(UserRoleInfo.RoleID), role.RoleID).Any();
            if (!hasRole)
            {
                // Assigning the Administrator role needs an administrator's context; the demo setup has no signed-in user.
                using (new CMSActionContext { UseGlobalAdminContext = true })
                {
                    userRoles.Set(new UserRoleInfo { UserID = info.UserID, RoleID = role.RoleID });
                }
            }
        }
        if (!string.Equals(info.UserName, email, StringComparison.OrdinalIgnoreCase))
        {
            // Xperience turns characters it doesn't allow in user names (such as + in an address) into _.
            Console.WriteLine($"supertext-demo: {prefix} signs in with the user name {info.UserName} (not the {prefix}_EMAIL address).");
        }
        var signsIn = await userManager.CheckPasswordAsync(new AdminApplicationUser(info), password);
        Console.WriteLine($"supertext-demo: {prefix} account {(existing is null ? "created" : "completed (it was an unfinished invitation)")} (role {roleName}); {prefix}_PASSWORD " +
            (signsIn ? "signs in." : "does NOT sign in: check the log above."));
    }
}
