# Installation

For administrators of an Xperience by Kentico project. Editors: see the [user guide](USER_GUIDE.md).

> Screenshots of the settings and language pages follow once the package's demo installation runs (see the [developer guide](DEVELOPER.md#demo-and-end-to-end-tests)).

## Requirements

- **Xperience by Kentico 31** (any 31.x refresh) on **.NET 10**. .NET 8 and 9 are out of support since November 2026, and the bundled Supertext SDK targets .NET 10.
- At least two **content languages** (Configuration → Languages).
- A **Supertext API v2 key** (a workspace key starting with `st_live_`). No Supertext account yet? Create one at [platform.supertext.com](https://platform.supertext.com/en/signup). Generate your API key at [platform.supertext.com → Settings → Integrations → API keys](https://platform.supertext.com/en/settings/integrations). (Not at supertext.com → Integrations → API: those are keys for the Classic API, v1.)
- Outgoing HTTPS from the application to `api-platform.supertext.com` (translations, key check) and, with version reports on, to `pluginhealth.supertext.com`.

## Install

The package is installed into your Xperience project (the ASP.NET Core application that runs the administration), like any other Xperience integration:

```sh
dotnet add package Supertext.Kentico.Xperience.Translation
```

Build and deploy the application as usual. Nothing else is needed: the package registers its services and pages itself (no change to `Program.cs`), and on the first start it creates one hidden settings key, `SupertextTranslationSettings`. It adds no database tables.

After the deployment you find:

- **Configuration → Supertext Translation** with *Settings* and *Language mapping*,
- a **Supertext** tab on content items in Content hub and on pages in website channels.

If the application runs on several instances or containers, make sure ASP.NET Core **data protection keys** are shared and kept between deployments (Xperience's SaaS environment does this). The stored API key is encrypted with them; if they are lost, the key can't be read anymore and has to be entered again (the event log says so).

## Update and uninstall

- **Update:** `dotnet add package Supertext.Kentico.Xperience.Translation` again (or raise the version in your `.csproj`), build, deploy. Settings are kept.
- **Uninstall:** remove the package reference, build, deploy. The tab and the application disappear. Drafts and language versions created with Supertext stay, they are ordinary Xperience content. The settings key `SupertextTranslationSettings` stays too; delete it with a database query if you want it gone.

## API key

Configuration → Supertext Translation → **Settings** → *API key*: paste the key and click **Save**. The key is checked right away (a cost-free request to Supertext) and the result is shown at the top of the page. The field stays empty after saving; leave it empty to keep the stored key, or enter a new one to replace it. **Check API key** checks the key in effect again at any time.

Instead of the settings page, you can set the key outside the database. It then wins over a key entered on the page:

| Where | Name |
| --- | --- |
| Environment variable | `SUPERTEXT_API_KEY` |
| `appsettings.json` (or any configuration source) | `Supertext:ApiKey` |

The key is never shown again, never logged and never sent anywhere but Supertext's API.

## Languages

Configuration → Supertext Translation → **Language mapping** lists every content language with the Supertext language it is translated into. Without your choice, the package uses the language whose code matches the content language's culture (`de-CH` → German (Switzerland)) or the obvious default (`de` → German (Germany), `en` → English (USA), `es-ES` → Spanish). Click a language to choose another one, for example:

- German (Switzerland) or Swiss German (Zurich or Bern) for a Swiss site,
- English (UK) instead of English (USA).

Languages marked **Please choose** have no obvious Supertext language (English (Ireland), German (Liechtenstein), a culture code Supertext doesn't know). They can't be translated until you pick one; editors who try get a message pointing here.

## Settings

| Setting | What it does |
| --- | --- |
| API key | See [API key](#api-key). |
| Form of address | *Supertext's default*, *Formal (Sie, vous, Lei)* or *Informal (du, tu, tu)*. Used for the languages that have both forms; English, Swiss German, Romansh, Albanian and Serbian always use the default. |
| Send version information to Supertext | On by default. Sends the versions of this package, Xperience and .NET, the installation's address and whether the API key works to Supertext Plugin Health, so Supertext can tell you about updates and problems. No content and no API key are sent. `SUPERTEXT_VERSION_REPORTS=0` in the environment turns it off regardless of the setting. |
| Version | The installed version, with a link to its release notes. |
| Send configuration to Supertext | Button. Sends, once, the Xperience integration packages the application runs (name and version) and the language mapping, so Supertext support can see your setup. Nothing is sent while version reports are off. |

Other environment variables (or configuration keys):

| Variable | Configuration key | Use |
| --- | --- | --- |
| `SUPERTEXT_SITE_URL` | `Supertext:SiteUrl` | The installation's public address for version reports, if the administration runs behind a proxy that hides it. |
| `SUPERTEXT_API_ENDPOINT` | `Supertext:Endpoint` | Another API address, for tests only (https, or http on localhost). |
| `SUPERTEXT_VERSION_REPORTS` | | `0`/`false`/`off`/`no` turns version reports off, `1`/`true`/`on`/`yes` on. |

## Expert review

Editors can order an **expert review**, where a Supertext expert checks and corrects the AI translation (Verification, or Optimisation with a briefing) from the **Expert review** tab of items and pages, and for several items at once under Configuration → Supertext Translation → **Expert reviews**. It uses the same API key; anyone who may change the item may order it (it is paid per order).

- **Table:** the package creates the table `Supertext_Review` (module *Supertext Translation*, class `Supertext.Review`) when the application starts, and adds new columns after updates. Uninstalling the package leaves the table; drop it by hand if you want.
- **Deliveries:** after the first order the package registers a webhook at Supertext, so delivered reviews are written into drafts within seconds. That needs a public **https** address that reaches `POST /supertext/reviews/webhook` (allow it in firewalls, WAFs and authentication proxies; every call is signed). The address is taken from the admin request, or set it with the environment variable `SUPERTEXT_SITE_URL` (or `Supertext:SiteUrl` in `appsettings.json`), e.g. when the administration runs on another host than the public site. Without a public address, editors click **Update status**.
- **Data protection keys:** the webhook's secret, like a key entered in the settings, is encrypted with ASP.NET Core data protection. Keep the keys persistent (see Microsoft's data protection docs, e.g. a shared folder or the database); if they are lost, the next order registers a new webhook and deliveries in between need *Update status*.

## Permissions

- **Configuration → Supertext Translation:** roles need the application's *View* permission to open it and *Update* to change the settings or the mapping (Configuration → Roles → a role → Permissions → Supertext Translation).
- **Supertext tab in Content hub:** the role's *Update* permission in the item's workspace.
- **Supertext tab on pages:** *Update* on the website channel application, and *Update* on the page (page permissions) unless the user is an administrator.
- **Supertext in a taxonomy** (translates tag names): *Update* on the Taxonomies application.
- **Expert review tab:** the same as the Supertext tab. **Expert reviews** page (history, bulk order): *View* on the Supertext Translation application; each item is ordered only if the user may change it.
- Drafts are saved with the editor's name. Xperience's workflows apply as usual: the translated draft waits in the workflow's first step.

## Version reports and the ping

With version reports on, Supertext Plugin Health may call `GET /supertext/ping?challenge=…` on your installation to check that it is reachable. The route needs no login, answers only with the challenge, and returns 404 while version reports are off. If you block unknown routes in front of the application, allow this one or turn version reports off.

## Troubleshooting

| Problem | What to do |
| --- | --- |
| No *Supertext Translation* application, no Supertext tab | The package isn't in the deployed application, or the role lacks the permissions above. Check that `Supertext.Kentico.Xperience.Translation.dll` is in the deployment. |
| "No Supertext API key is set" | Enter the key under Settings, or set `SUPERTEXT_API_KEY`. |
| "Supertext rejected the API key" | The key is wrong, expired or an API v1 key. API v2 needs a workspace key starting with `st_live_`. Generate one at [platform.supertext.com → Settings → Integrations → API keys](https://platform.supertext.com/en/settings/integrations). |
| "… isn't mapped to a Supertext language" | Choose a Supertext language for it under Language mapping. |
| "Your Supertext account has no credit left" | Top up the account on supertext.com. |
| "Translated, but Xperience couldn't save the draft" | The item is locked by another user, or in a workflow step the editor may not edit. Details are in the event log (System → Event log, source `ContentTranslator`). |
| The stored key stopped working after a deployment | The data protection keys changed; enter the key again (see [Install](#install)). |
| The settings page shows a warning that the key couldn't be checked | Supertext wasn't reachable from the application. Check outgoing HTTPS to `api-platform.supertext.com`. |
