# Developer guide

## Overview

`Supertext.Kentico.Xperience.Translation` is a NuGet package for Xperience by Kentico 31 (.NET 10). It runs inside the customer's Xperience application, like Kentico's own integrations (Lucene, Algolia): Xperience has no app marketplace and no OAuth install flow, and content can only be written through Xperience's in-process APIs, so there is no hosted service (unlike the Wix, Mailchimp, HubSpot and Shopify apps).

It adds:

- **Configuration → Supertext Translation** (`Admin/SupertextApplication`): *Settings* (`Admin/SettingsPage`) and *Language mapping* (`Admin/LanguageMappingPages`), built from Xperience's own page templates (edit form, listing), so the package ships no client-side code. The application tile uses Xperience's built-in *Translate* icon: applications can only use icons from Xperience's own icon set, so the Supertext logo (`icon.png`, the same logo as the Craft CMS plugin's icon; the source SVG is in the private repo `supertext/integrations-demo-assets` under `brand/`) is the NuGet package icon instead.
- a **Supertext** tab on content items (child of `ContentItemEditSection`) and on pages (child of `WebPageLayout`): `Admin/TranslateTabs`, an edit form whose submit translates.
- `GET /supertext/ping` (`Controllers/PingController`) for Supertext Plugin Health. Reports and the ping answer name the package by its slug, `kenticocms-supertext-translation` (`VersionReports.PluginSlug`: the GitHub repository name in lower case, the identifier the admin plane, platform-api and Plugin Health share; list in `integrations-demo-assets` → `DEMOS.md`).

```
src/Supertext.Kentico.Xperience.Translation/
  SupertextTranslationModule.cs   module: services (OnPreInit), settings key (on start), resource registration
  ServiceCollectionExtensions.cs  AddSupertextTranslation()
  SupertextResources*.resx        UI texts: English, German, French, Italian
  Core/                           no Xperience dependency, unit-tested
    LanguageMapping.cs            content languages → Supertext codes
    TranslatableFields.cs         which fields are sent, segments, display name, field sizes
    TaxonomyTexts.cs              which taxonomy and tag texts are sent, title length
    ReviewLogic.cs                expert review: files, quotes, signature, webhook address, briefing
    SupertextApi.cs               the SDK's API v2 client: key, endpoint, translate, error codes
    Messages.cs                   error/key-check → resource key; HTML → plain text for notifications
    SupertextSettings.cs          settings JSON
    VersionReports.cs             Plugin Health glue (reports, key check, ping)
    PackageVersion.cs             version from the assembly
  Services/                       Xperience side
    SettingsStore.cs              settings key, data protection, environment overrides
    ContentLanguages.cs           content languages
    ContentTranslator.cs          read source version → translate → create/update drafts
    TaxonomyTranslator.cs         taxonomy and tag titles/descriptions → their per-language metadata
    SupertextReporting.cs         runs the reporter, stores its state
    XperienceCompat.cs            calls whose signature differs between 31.x refreshes
  Reviews/                        expert review (Supertext's fused file service)
    SupertextReviewInfo.cs        table Supertext_Review (object type supertexttranslation.review)
    ReviewsInstaller.cs           creates/extends the module and the table on start
    ReviewService.cs              quote, order, webhook registration, status, write-back
  Admin/                          administration pages, form option providers, page parameter binder
  Controllers/                    PingController (GET supertext/ping), ReviewWebhookController (POST supertext/reviews/webhook)
lib/supertext-plugin-health/      bundled Supertext Plugin Health (do not edit)
tests/                            xUnit v3 tests (Core, resources)
tools/XperienceApiCheck/          checks the 31.0.0 build against a newer refresh (see Xperience versions)
```

The root namespace `Supertext.Kentico.Xperience.Translation` contains `Kentico`. Inside it, a qualified name like `Kentico.Xperience.Admin.Base.X` resolves to `Supertext.Kentico.Xperience…` and fails: refer to Kentico types through `using` directives at the top of the file (or `global::`).

## How a translation works

`Services/ContentTranslator.TranslateAsync`:

1. Loads the content item, the source language (the language version the editor has open) and its language metadata (display name). Folders and the website root have no content type and are refused.
2. Reads the source version's latest data (`IContentItemDataInfoRetriever.GetContentItemData(…, isLatest: true)`, the draft if there is one) and the content type's form fields, reusable field schemas included (`FormHelper.GetFormInfo(ReusableFieldSchemaUtils.GetPrefixedContentTypeName(className))`), as AIRA's translation does.
3. `Core/TranslatableFields` picks the fields: data type `text`, `longtext` or `richtexthtml`; the field's **Include in translation** setting on (`FormFieldPropertyEnum.IncludeInTranslation`, default true, the switch AIRA uses); not edited with a non-prose component (code editor, code name, e-mail, link, drop-down, radio group, tag selectors, …); not blank. Plus the display name (key `__displayName`). Rich text is one HTML segment per field; everything else plain text.
4. Per target language, one after the other: if a language version exists and *Overwrite* is off, skip. Otherwise translate (`Core/SupertextApi.TranslateAsync`, API v2) and write:
   - **new language version:** all field values copied from the source (asset fields as `ContentItemAssetMetadataWithSource` pointing at the source file with a new identifier, so Xperience copies the file), translated values on top; then `IContentItemManager.TryCreateLanguageVariant` (reusable and headless items) or `IWebPageManager.TryCreateLanguageVariant` (pages, so the URL is created). The new version is a draft.
   - **existing version (Overwrite):** `TryCreateDraft` (a no-op if it is already a draft), `TryUpdateDraft` with only the translated fields, and the display name through `UpdateLanguageMetadata`.
   Plain-text values longer than their `text` field's size are cut at a word boundary (counted and reported to the editor); rich text is never cut. Display names are one line of at most 100 characters.
5. Nothing is published. Workflows apply as for any draft.

Errors from Supertext become one result per language with a message (`Core/Messages.ForError`); a 401/403 also tells Plugin Health the key is invalid. Unexpected exceptions while saving go to the event log (`ContentTranslator`, `SAVE`).

## How tags are translated

Configuration → Taxonomies → a taxonomy → **Supertext** (`Admin/TaxonomySupertextPage`, a page under Xperience's `TaxonomyEditSection`, *Update* on the Taxonomies application). Xperience keeps a taxonomy's title (`TaxonomyTitle`) and its tags' titles and descriptions (`TagTitle`, `TagDescription`) in the **default content language**; the other languages are in `TaxonomyMetadata` / `TagMetadata` (JSON, `Translations` keyed by `ContentLanguageGUID`), which the tag edit form reads and writes. `Services/TaxonomyTranslator`:

1. loads the taxonomy and its tags, and the default language's texts;
2. per target language: `Core/TaxonomyTexts.Segments` picks the non-blank default-language texts whose translation is empty (all of them with *Overwrite*), keyed `taxonomy.title`, `tag.<guid>.title`, `tag.<guid>.description`; one API v2 request, plain text;
3. writes the translations into the metadata (titles one line, at most 200 characters like the edit form) and saves the taxonomy and each changed tag with `IInfoProvider<…>.Set`. Other languages' translations are kept. Tags have no drafts, so this is live at once.

The page preselects the languages in which the taxonomy or a tag has no title yet.

## Expert review

An AI translation checked and corrected by a Supertext expert: Supertext's "fused" file service on API v2 (`translate/fused/file`, `…/quote`, `…/{id}/status`, `…/{id}/translation`) through the Supertext SDK's `V2.SupertextClient` (`QuoteFusedFileAsync`, `OrderFusedFileAsync`, `GetFusedFileStatusAsync`, `DownloadFusedFileAsync`, `CreateWebhookAsync`, `Webhooks.Verify`). Same workspace key as the AI translation; no separate permission (decision, December 2026): anyone who may change the item may order.

```
Expert review tab (ContentItemReviewTab / WebPageReviewTab)        Expert reviews → Order for several items (ReviewBulkOrder)
   │  ReviewOrderFlow.SubmitAsync: same signature (items, source, targets, service) as the user's pending quote? → order, else quote
   ▼
ReviewService.QuoteAsync: per item ContentTranslator.PrepareAsync (texts with Include in translation, display name);
   per target language: one HTML translation file (SDK TranslationFiles.ExportHtml) with every item's segments,
   keys "<contentItemId>.<key>", reference "supertext-order:<guid>:<source>:<target>" → QuoteFusedFile
   → ReviewQuoteResult in IMemoryCache (1 h; the user's latest quote too)
ReviewService.PlaceAsync (second click): per language OrderFusedFile with the same file built again → one
   Supertext_Review row per item and language (TranslationID shared, OrderGuid shared, price and words on the first row)
   → EnsureWebhookAsync (public https only)
Supertext → POST supertext/reviews/webhook (signed) → HandleWebhookAsync → CheckOrderAsync(translation_id)
Update status (tab, history list) ───────────────────────────────────→ CheckOrderAsync
   status failed → rows failed (Supertext's reason); completed → DownloadFusedFile → ReviewLogic.ReadFile (reference
   checked) → per row: PrepareAsync again → ReviewLogic.ImportItem (SDK ImportTranslations with this item's keys only)
   → ContentTranslator.WriteAsync (new language version or new draft, like the AI translation) → status written
```

Decisions (modelled on the Craft CMS plugin):

- **One file per language, several items in it:** Supertext charges a minimum per order, so the bulk order sends one file per language with all items (at most `ReviewLogic.MaxItems` = 50); a single item is an order of one. The file keeps markup and keys, so the write-back is the SDK's import: HTML may only use the source's tags and attributes; texts it leaves out (`invalid_markup`, `missing`, `untranslated`) are counted in the row's note.
- **Two clicks:** the first click quotes (nothing is ordered); the same click again within an hour with the same items, languages and service orders. The price depends on whether there is a briefing, not on its text, so the final briefing is taken at the second click.
- **Service:** Supertext's API has no service field: a briefing orders Optimisation, none Verification. *Optimisation* requires a briefing (at most 2,000 characters).
- **Webhook, Update status as fallback, no polling:** after the first order the package registers a webhook for `translation.fused_file.completed` and `.failed` at `<site>/supertext/reviews/webhook`, once per site address and API key, only for public https addresses (`ReviewLogic.IsPublicUrl`). The site address is `SUPERTEXT_SITE_URL` (or `Supertext:SiteUrl`), else the address of the admin request. The secret (shown once by Supertext) is stored encrypted with data protection in the settings JSON (`ReviewWebhookId`, `ReviewWebhookUrl`, `ReviewWebhookKeyTag` = a hash tag of the key, `ProtectedReviewWebhookSecret`). If the secret can't be decrypted (lost data protection keys), the next order registers a new webhook. The controller only verifies the signature (Standard Webhooks, 300 s) and checks the order named in `data.translation_id`; nothing from the call is written.
- **Table `Supertext_Review`:** a module class created by `ReviewsInstaller` on every start (new fields are added; nothing is removed), the way Xperience packages add tables. One open review per item and language; a written row is never written again; a row whose write failed can be retried with *Update status*.
- **Web pages:** ordered from the page's tab (the page and channel are known there); an item ordered in the bulk form that is a page is written as a page too (`WebPageItemInfo` looked up). The bulk form's item selector shows Content hub items only.
- **Not (yet):** cancelling, reviews in an E2E run (paid), Page Builder widgets.

Unit tests: `ReviewLogicTests` (quotes, rounding, public addresses, briefing, signature, a two-item file through export, delivery and import).

## Supertext API (v2)

The package uses **Supertext's API v2**, the platform API (`https://api-platform.supertext.com/v1/`), through the Supertext SDK's `Supertext.Sdk.V2.SupertextClient`:

- **Key:** a workspace key `st_live_…`, sent as `Authorization: Bearer <key>`. A pasted `Bearer ` is stripped (`SupertextApi.NormalizeApiKey`).
- **Translation:** `TranslateTextsAsync` with keyed segments: plain-text segments in `POST translate/ai/text` requests of up to 10,000 characters, HTML segments in separate requests with `tag_handling: html` (so each field is translated on its own), a single longer segment through the file endpoint as an HTML document. Blank segments come back unchanged without being sent.
- **Politeness:** `more`/`less` only for targets that offer it (`LanguageMapping.PolitenessFor`); otherwise the default, which Supertext would otherwise reject.
- **Key check:** `GET account` (cost-free), via the SDK's `CheckApiKeyAsync`.
- **Errors:** the SDK's v2 codes (`missing_api_key`, `authentication_failure`, `insufficient_credit`, `invalid_request`, `too_many_requests`, `service_unavailable`, …) map to the messages in `Core/Messages`. HTTP 429 is retried by the SDK (up to 4 times).
- **Endpoint override:** `SUPERTEXT_API_ENDPOINT` / `Supertext:Endpoint`, only https (or http on localhost, for a stand-in). Anything else is ignored so the key is never sent in clear text.

There is no *Classic API* (v1) option, unlike the older plugins: this package was built on v2 from the start. Watch links in rich text when testing against the live API: in November 2026 v2 mishandled links in some plugins (the reason the others default to v1).

## Language codes

`Core/LanguageMapping`, by the SDK's `Languages` rules (the same in every Supertext plugin):

1. **The mapping** (Configuration → Supertext Translation → Language mapping), keyed by the content language's **code name**, stored in the settings JSON. A drop-down per language with the SDK's `TargetOptions()` (English name and code); the empty option means "use the suggestion".
2. Else **an exact match** of the language's **culture format** (`ContentLanguageCultureFormat`, e.g. `de-CH`, `fr_CH`), then of its code name.
3. Else **the SDK default** where one is obvious (`de` → `de-DE`, `en` → `en-US`, `es-ES` → `es`, `zh-TW` → `zh-Hant`).
4. Else the error `unsupported_language`: nothing is sent, and the editor is told which language to map.

As the source, a mapped code is sent in its source form (`de-CH` → `de`, `gsw-u-sd-chzh` → `gsw`). Unit tests: `LanguageMappingTests`.

## UI texts

`SupertextResources.resx` (English) and `.de`, `.fr`, `.it`, registered with `[assembly: RegisterLocalizationResource(typeof(SupertextResources), …)]` for the usual admin cultures (`en-us`, `de`, `de-ch`, `fr-ch`, …; a regional culture falls back to its language). Page names and form labels use localization expressions (`{$supertext.settings.page$}`), code uses `LocalizationService.GetString(key)`. Formal address (Sie, vous, Lei); "Supertext", placeholders and URLs are never translated.

Notifications (`AddSuccessMessage` etc.) can't show HTML in Xperience 31.0, so texts with links go through `PlainText.FromHtml` there (link text followed by the URL); callouts on the pages show them as links that open in a new tab.

`LocalizationTests` checks that every key used in the code exists, that no key is unused, that all four files have the same keys, placeholders, tags and URLs, that German, French and Italian use the formal address, and that the compiled satellite assemblies fall back from `de-CH` to `de`.

## Settings storage

One hidden settings key, `SupertextTranslationSettings` (`KeyIsCustom`, `KeyIsHidden`, created on application start by `SettingsStore.EnsureKey`), holds `Core/SupertextSettings` as JSON: the API key encrypted with ASP.NET Core data protection (purpose `Supertext.Kentico.Xperience.Translation.ApiKey`), the form of address, the language mapping, the version reports switch and Plugin Health's reporter state. Writes go through `SettingsStore.UpdateAsync` (one writer at a time per process). The environment and configuration win over the stored key (`SUPERTEXT_API_KEY`, `Supertext:ApiKey`).

## Version reports (Supertext Plugin Health)

`Core/VersionReports` wraps Plugin Health's `InstallationReporter` with the SDK's v2 key check; `Services/SupertextReporting` runs it and stores the state:

- after the settings are saved and on *Check API key* (key check, `installed` / `settings_saved`),
- in the background when an editor translates (`onRequest`),
- once when Supertext rejects the key during a translation (`authentication_failed`),
- on *Send configuration to Supertext*: the loaded assemblies named `Kentico.Xperience.*`, `XperienceCommunity.*` or `*.Xperience.*` that don't carry Xperience's own version (Kentico ships its own packages in lockstep), and the language mapping (`PluginHealth.LanguageMapping(culture, supertextCode)`).

The site URL is `SUPERTEXT_SITE_URL` / `Supertext:SiteUrl`, else the administration request's address. `GET /supertext/ping` answers with Plugin Health's `PingResponse` while reports are on (404 otherwise); the controller is found by MVC's application part discovery in the customer's app. Nothing here may throw into a request. Plugin Health reads the dashboard address from the embedded `lib/supertext-plugin-health/config.json` (resource name ending in `PluginHealth.config.json`; the vendor script copies it).

## Supertext SDK and bundled Plugin Health

The package uses the .NET Supertext SDK from NuGet, [Supertext.Sdk](https://www.nuget.org/packages/Supertext.Sdk) (source: [Supertext-API-SDK-Guide](https://github.com/Supertext/Supertext-API-SDK-Guide), `sdk/dotnet`; namespaces `Supertext.Sdk`, `.V1`, `.V2`, `.Files`), as a normal package dependency: installing this package brings it along. Dependabot proposes new SDK versions right away (no cooldown for `Supertext.Sdk`). Protocol fixes go into the SDK repo and reach this package through a new SDK release; never work around them here. Until December 2026 the SDK was a renamed copy in `lib/supertext-sdk/`.

`lib/supertext-plugin-health/` is still a copy of Supertext Plugin Health ([Commando-Center-Supertext-Translation](https://github.com/Supertext/Commando-Center-Supertext-Translation) → `plugin-health/dotnet`, not on NuGet), namespace `Supertext.Kentico.Xperience.Translation.PluginHealth`, compiled into the package's assembly. Never edit it: fix it upstream, then

```sh
scripts/vendor-plugin-health.sh [commit-or-branch]  # or PLUGIN_HEALTH_DIR=/path/to/clone …
```

run the tests and commit with a CHANGELOG entry. `COMMIT` and `VERSION` in the folder say what is bundled (Plugin Health 0.4.0).

## Xperience versions

The package supports every Xperience by Kentico 31.x refresh. It is compiled against the oldest, 31.0.0, so it only uses APIs that exist there; CI also builds it against the newest 31.x. Building is not enough, though: a method whose signature changes in a later refresh (even by gaining an optional parameter) still compiles, but the 31.0.0 build then throws `MissingMethodException` in the CMS. That happened with `ContentItemDataConverter.ConvertToSystemType`, which got a third parameter by 31.11.

`scripts/check-xperience-api.sh [version]` finds such changes: it builds the package against 31.0.0 and checks that every Xperience member it calls exists, with the same parameters, in the given refresh (default `31.*`, the newest), using `tools/XperienceApiCheck`. CI runs it in the `31.*` job. When it reports a member, call it through `Services/XperienceCompat.cs`, which picks the overload that exists at runtime.

## Local setup and tests

```sh
dotnet build src/Supertext.Kentico.Xperience.Translation
dotnet test tests/Supertext.Kentico.Xperience.Translation.Tests
dotnet pack src/Supertext.Kentico.Xperience.Translation -c Release -o packages
```

Build against another Xperience version with `-p:KenticoVersion=31.11.0` (or `31.*`). The tests use a fake HTTP handler for Supertext's API and Plugin Health; they never call the live API.

To try the package in an Xperience project, reference the local build (`dotnet add package Supertext.Kentico.Xperience.Translation --source ./packages`) in a project created with `dotnet new kentico-xperience-sample-mvc` (needs SQL Server and an Xperience license key).

## Demo and end-to-end tests

### Demo (Railway: supertext-cms-demos → Kentico CMS)

`demo/Dockerfile` (built from the repository root) generates Kentico's **Dancing Goat** sample site from Kentico's own template (`dotnet new kentico-xperience-sample-mvc`, version `KENTICO_VERSION`, default 31.11.0), so no Kentico code is copied into this repository, references the package from `src/` and adds `demo/overlay/`:

- `SupertextDemo/DemoSetupModule.cs`: on every start, idempotent: stores `KENTICO_LICENSE_KEY` (settings key `CMSLicenseKey`) when it differs, adds German (Switzerland) `de` (`de-CH`) and French (Switzerland) `fr` (`fr-CH`) next to Dancing Goat's English `en` and Spanish `es`, and creates the demo accounts if they don't exist: `DEMO_ADMIN_*` with the *Administrator* role, `DEMO_EDITOR_*` with Dancing Goat's *DancingGoat.DigitalChannelManager* role (Xperience has no editor role out of the box; this one edits Content hub and the website channel). Existing accounts are never changed; a password Xperience refuses skips that account with a warning in the log. Users sign in with the e-mail address.
- `SupertextDemo/HealthController.cs`: `GET /health` for Railway's health check.

`demo/entrypoint.sh` installs the database on the first start with Kentico's `dbmanager` (Dancing Goat sample data; the built-in `administrator` gets a random password), retrying while SQL Server isn't reachable, then starts the site on `$PORT`. The connection string and the macro signature salt (derived from the SQL password, so it is stable without being stored) come from the environment; dbmanager's copy in `appsettings.json` is removed again. `DEMO_RECREATE_DATABASE=1` installs the database again (deletes all demo content).

Variables (only in Railway; see `demo/.env.example`): `SQL_SA_PASSWORD` (reference to the *MS SQL Server* service's `MSSQL_SA_PASSWORD`), `SQL_SERVER` (default `server.railway.internal`), `KENTICO_LICENSE_KEY`, `DEMO_ADMIN_EMAIL`, `DEMO_ADMIN_PASSWORD`, `DEMO_EDITOR_EMAIL`, `DEMO_EDITOR_PASSWORD`, `SUPERTEXT_API_KEY` (an API v2 key). Demo passwords must meet Xperience's default rules (at least 8 characters, including a symbol); otherwise the account is skipped with a warning naming the rule. The accounts are saved directly with `IInfoProvider<UserInfo>` and Xperience's password hasher: `UserManager<AdminApplicationUser>.CreateAsync` would only *invite* the user (disabled, pending registration, random password). An account still pending registration (such an invitation) is completed with the variable's password; other existing accounts are never changed. On every start the log says whether each `DEMO_*_PASSWORD` signs in. The user name is the `DEMO_*_EMAIL` address, except that Xperience turns characters it doesn't allow in user names into `_` (`name+kentico-admin@example.com` signs in as `name_kentico-admin@example.com`); the log shows the user name to use. The demo's ASP.NET Core data protection keys live in the container, so an API key saved on the settings page is unreadable after a redeploy: on Railway the key comes from `SUPERTEXT_API_KEY`. SQL Server runs as its own service, *MS SQL Server*, built from `demo/mssql/Dockerfile` (Microsoft's `mssql/server:2022` image, Express edition, volume on `/var/opt/mssql`, region Amsterdam, private name `server.railway.internal`). Microsoft's image alone doesn't run on a Railway volume: the volume belongs to root while SQL Server runs as `mssql`, and Railway's volumes report 16 KB sectors, so SQL Server logs "misaligned log IOs" while opening `master` and crashes with a stack overflow, writing a 1 GB dump each time. `demo/mssql/railway-entrypoint.sh` (adapted from github.com/two-workspaces/mssql, MIT) gives the volume to `mssql`, turns on trace flag 1800 and keeps dumps small. It writes `/var/opt/mssql/.supertext-sql-ready` once SQL Server has come up; system databases found without that marker never finished their first start (their `master` still points at Microsoft's build paths) and are deleted, so SQL Server sets itself up again. Watch paths keep the two services apart: *MS SQL Server* redeploys only for `demo/mssql/**`.

Without a license key Xperience answers every request with HTTP 500 ("You don't have a valid license"), `/health` included. Uploaded files and the data protection keys live in the container and are lost on a redeploy; the database keeps the content.

Local run (needs Docker; SQL Server in a second container):

```sh
docker run -d --name mssql -p 1433:1433 -e ACCEPT_EULA=Y -e MSSQL_PID=Express -e MSSQL_SA_PASSWORD='<password>' mcr.microsoft.com/mssql/server:2022-latest
docker build -f demo/Dockerfile -t kentico-demo .
docker run --rm --network host -e SQL_SERVER=localhost -e SQL_SA_PASSWORD='<password>' -e PORT=8085 \
  -e KENTICO_LICENSE_KEY='<key>' -e DEMO_ADMIN_EMAIL=… -e DEMO_ADMIN_PASSWORD=… kentico-demo
```

The image is large (about 5 GB: the .NET SDK is the runtime, because dbmanager runs against the project).

### End-to-end tests and screenshots

Not set up yet: `.github/workflows/e2e.yml` will start SQL Server and the demo in CI (secrets `KENTICO_LICENSE_KEY` and `SUPERTEXT_API_KEY_V2`), translate a content item and a page against the real Supertext API with a headless browser, and take the docs screenshots.

## CI, code quality and security checks

- `ci.yml`: build and unit tests against Xperience 31.0.0 (the oldest supported) and the newest 31.x, pack, upload the `.nupkg` as an artifact.
- `checks.yml`: actionlint and zizmor on every push and pull request, dependency review on pull requests.
- `links.yml`: lychee on the docs, weekly and on docs changes; broken links open the issue "Broken links in the docs" (exclusions in `.lycheeignore`).
- `security-scan.yml`: Semgrep (C#, secrets, OWASP, GitHub Actions), weekly and on code changes; `lib/` is excluded (scanned upstream).
- `scorecard.yml`: OpenSSF Scorecard.
- `support-triage.yml`: support requests from integrations.supertext.com arrive as issues labelled `support` and are triaged by Claude (answers in the sender's language, bug fixes as pull requests for review, feature requests labelled for Remy).
- Dependabot: NuGet and GitHub Actions, weekly; `dependabot-merge.yml` merges minor and patch package updates once all other checks pass.
- All actions pinned to commit SHAs; checkouts with `persist-credentials: false`; workflows default to `permissions: contents: read`.

## Dependency updates

- `Kentico.Xperience.Admin` is the **lowest supported Xperience version** (31.0.0), not "the latest": Dependabot ignores it (`.github/dependabot.yml`), and CI also builds against the newest 31.x. Raise it only when the package needs a newer API, and say so in the CHANGELOG (sites must update Xperience first). Move to 32.0.0 when Kentico ships the 2027 major.
- `NuGetAuditMode` is `direct`: the Kentico packages bring their own dependencies (Magick.NET and others with advisories in 31.0.0), which sites update together with Xperience.
- Minor and patch updates of the test packages and GitHub Actions: Dependabot, merged automatically (packages) or by hand (Actions).

## Releasing

- **OpenSSF Best Practices badge** ([project 17921](https://www.bestpractices.dev/projects/17921), badge in the README): a self-assessment on bestpractices.dev, edited by Remy's GitHub account. It points to `CONTRIBUTING.md`, `SECURITY.md`, the tests, CI and these checks; when one of them changes, update the answers there too.
1. Move the *Unreleased* entries in `CHANGELOG.md` into a new `## X.Y.Z — YYYY-MM-DD` section (keep an empty *Unreleased* above it).
2. Set the same version in `<Version>` of `src/Supertext.Kentico.Xperience.Translation/Supertext.Kentico.Xperience.Translation.csproj` (the official version source; the settings page reads it from the assembly).
3. Push to `main`. `release.yml` tags `vX.Y.Z` and creates the GitHub release (0.x as pre-releases). Never tag by hand.

The package's README (shown on nuget.org) is `README.md` up to the shared plugin list (`<!-- supertext-plugins:start`), cut at pack time by the target `SupertextPackageReadme` in the `.csproj`. The job *Publish to NuGet* (environment `nuget`) then packs the tagged version and pushes it to nuget.org ([Supertext.Kentico.Xperience.Translation](https://www.nuget.org/packages/Supertext.Kentico.Xperience.Translation)) with trusted publishing: no secrets. nuget.org trusts `release.yml` in this repository through a policy of the profile `remy.blaettler` (repository owner `supertext`, repository `KenticoCMS-Supertext-Translation`, workflow `release.yml`, environment `nuget`); if the repository, the workflow file or the environment is renamed, update the policy too. To publish an already released version again (for example after a failed push), run *Release* by hand (*Run workflow*): it then publishes only to NuGet.

## Known limitations and roadmap

- Verified in the licensed demo (Xperience 31.11): the Supertext tab in Content hub and translating a content item into a draft. Not yet verified there: pages in a website channel, overwrite, and the taxonomy page.
- Page Builder widgets (`ContentItemCommonDataVisualBuilderWidgets`) and linked content items aren't translated yet.
- No *Export for translation* / *Import translation* (XLIFF/HTML) yet; the SDK package already has `TranslationFiles`.
- No Supertext Localization Review (review service) yet. Expert review (a Supertext expert checks and corrects the translation) is there: see *Expert review*.
- Translations run in the request; very large pages into many languages can take a minute. A background job with progress would be the next step.
- Uses a few public types from Kentico's `*.Internal` namespaces (`IContentItemDataInfoRetriever`, `ReusableFieldSchemaUtils`, `IContentItemAssetPathProvider`, `IWebPageAclRolePermissionEvaluator`), the same AIRA uses; Kentico may change them in a refresh. The CI build against the newest 31.x and `scripts/check-xperience-api.sh` catch that.
