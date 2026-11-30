using CMS.Membership;
using Kentico.Xperience.Admin.Base;
using Kentico.Xperience.Admin.Base.UIPages;
using Supertext.Kentico.Xperience.Translation.Admin;

[assembly: UIApplication(
    identifier: SupertextApplication.IDENTIFIER,
    type: typeof(SupertextApplication),
    slug: "supertext-translation",
    name: "{$supertext.app.name$}",
    category: BaseApplicationCategories.CONFIGURATION,
    icon: Icons.Translate,
    templateName: TemplateNames.SECTION_LAYOUT)]

namespace Supertext.Kentico.Xperience.Translation.Admin;

/// <summary>
/// Configuration → <b>Supertext Translation</b>: the settings and the language mapping. Roles need the
/// application's <i>View</i> permission to open it and <i>Update</i> to change anything.
/// </summary>
[UIPermission(SystemPermissions.VIEW)]
[UIPermission(SystemPermissions.UPDATE)]
public sealed class SupertextApplication : ApplicationPage
{
    public const string IDENTIFIER = "Supertext.Kentico.Xperience.Translation";
}
