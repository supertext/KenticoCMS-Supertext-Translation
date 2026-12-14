# Working on this repository

Part of Supertext's "translation plugins for the top 20 open source CMS" project. Each CMS has its own repo named `Supertext/<CMS>-Supertext-Translation` (this one: `Supertext/KenticoCMS-Supertext-Translation`, package `Supertext.Kentico.Xperience.Translation`).

## Documentation rule (always)

Every plugin repo keeps three guides, and **every change that affects behaviour, settings, installation or the code structure updates them in the same commit**:

| File | Audience | Must cover |
| --- | --- | --- |
| `docs/INSTALLATION.md` | Administrators | Requirements, install/update/uninstall, API key, language setup, all settings, troubleshooting |
| `docs/USER_GUIDE.md` | Editors | How to translate and review in the CMS's own UI, what is and isn't translated, what errors mean |
| `docs/DEVELOPER.md` | Developers | Architecture, Supertext API protocol, local setup, tests, CI/deploy, releasing, known limitations/roadmap |

Also: `README.md` stays a short overview linking the three guides, and `CHANGELOG.md` gets an entry under *Unreleased* for every user-visible change. Before finishing any task, check the docs still match the code.

## Supertext account and API key links (always)

Everywhere an administrator enters or is told about the API key — the settings field's help text, the "no API key" / "authentication failed" messages, `docs/INSTALLATION.md`, `README.md` and the demo's `.env.example` — show both links (same as the WordPress plugin):

- Create a Supertext account (or log in): https://platform.supertext.com/en/signup (this package uses the platform API only; supertext.com's sign-up is for the Classic API)
- Generate the API v2 key: https://platform.supertext.com/en/settings/integrations (platform.supertext.com → Settings → Integrations → API keys). This package uses API v2 only; the Classic API page (supertext.com → Integrations → API) gives v1 keys that don't work here.

Wording: "No Supertext account yet? Create one at platform.supertext.com. Generate your API key at platform.supertext.com → Settings → Integrations → API keys." In the UI, links open in a new tab (`target="_blank" rel="noopener"`); where the CMS shows plain text only, use the bare URLs. New screens or messages that mention the key get the links too.

## UI languages (always)

The plugin's own UI (buttons, panels, dialogs, settings, permissions, messages) is available in English, German, French and Italian through the CMS's own translation mechanism, so it follows the user's back-end language. New or changed strings get all four languages in the same commit. Formal address (Sie, vous, Lei), the CMS's own terms in each language, "Supertext", placeholders and URLs never translated.

## Plugin list (always)

`README.md` ends with the shared list of all Supertext plugins (between the `<!-- supertext-plugins:start -->` and `<!-- supertext-plugins:end -->` markers). It is identical in every Supertext plugin repo: when a plugin is added, renamed or its description changes, update the list in **all** repos, not just this one.

## Releases (always)

Releases are published by `.github/workflows/release.yml`: never tag or create a GitHub release by hand. To release, follow `docs/DEVELOPER.md` → *Releasing* (new version section in `CHANGELOG.md`, same number in the version files) and push to `main`. A push without a new version releases nothing.

## Repo setup (always)

Every Supertext plugin repo has, and a new one gets from the start:

- `LICENSE` matching the license its manifest declares (`composer.json`, `package.json`, `pyproject.toml`, `.csproj`, plugin header).
- `SECURITY.md`: report vulnerabilities privately through GitHub's private vulnerability reporting or support@supertext.com, never in public issues.
- `.github/dependabot.yml`: weekly updates for its package ecosystem and GitHub Actions, minor and patch updates grouped into one pull request.
- `.github/workflows/checks.yml` (actionlint + zizmor on every push and PR, dependency review on PRs) and `.github/workflows/links.yml` (lychee weekly and on docs changes; broken links open the issue "Broken links in the docs"). Third-party actions are pinned to commit SHAs.
- `.github/workflows/dependabot-merge.yml`: merges Dependabot's minor and patch package updates once all other checks pass (built-in token, so GitHub Actions updates and majors stay for a person). See `docs/DEVELOPER.md` → *Dependency updates*.
- On GitHub: the About box filled in (one-sentence description, website https://www.supertext.com, topics), `main` protected against force-pushes and deletion, Wiki and Projects off, Dependabot alerts and private vulnerability reporting on, secret scanning with push protection and CodeQL default setup on, and the Supertext social preview image.
- A row in the plugin list (see *Plugin list*) and in the org profile (`Supertext/.github` → `profile/README.md`).

Claude sessions can't change GitHub repo settings (HTTP 403): add a new repo to Remy's setup script (`set-github-about`) instead of trying.

## Checks and alerts (always)

Before starting work in a repo, look at its open findings and fix what the task touches or what is quick: code scanning alerts (`gh api 'repos/Supertext/<Repo>/code-scanning/alerts?state=open'`), secret scanning alerts (`…/secret-scanning/alerts?state=open`), open Dependabot PRs and the issue "Broken links in the docs". New workflows and workflow changes must pass actionlint and zizmor; PHP code must pass PHPStan at the repo's level. See `docs/DEVELOPER.md` → *Code quality and security checks*.

## Demo accounts rule (always)

Every demo must be usable right after deployment, without anyone registering in a browser. On **every start**, the demo creates these accounts if they don't exist yet:

| Variables | Account |
| --- | --- |
| `DEMO_ADMIN_EMAIL`, `DEMO_ADMIN_PASSWORD` | Full administrator (for Supertext staff) |
| `DEMO_EDITOR_EMAIL`, `DEMO_EDITOR_PASSWORD` | Editor-level account that can translate content in every demo language; used for automated tests and screenshots. Where the CMS has no editor role that works out of the box, use the closest role and document it. |

- Existing accounts are never modified: no password resets from variables, no duplicates on restart.
- A password that doesn't meet the CMS's own password rules skips that account with a clear warning in the log. The demo still starts.
- Values live only in the hosting platform's variables (Railway). Never in the repo, in chat or in logs. Log the variable name, never the password.
- If the CMS has a first-run "create admin" screen, these accounts replace it. Document that once `DEMO_*` is set, the screen no longer appears.
- If a demo already used CMS-specific names (e.g. `TYPO3_ADMIN_*`, `PAYLOAD_ADMIN_*`), keep them as fallbacks for `DEMO_ADMIN_*`.
- The demo also seeds its target languages and at least one sample entry in the source language, and makes sure the editor account can access every target language.
- Document the variables in `docs/DEVELOPER.md` (demo section) and in the demo's `.env.example`.

## Screenshots rule (always)

The user guide and installation guide of every plugin include screenshots of the real UI: at least the translate action before and after translating, a translated result, the overwrite or retranslate warning if there is one, the plugin's settings or configuration screen, and the CMS's language setup. Screenshots are taken from the repo's own demo with the headless browser, by a committed script (e.g. `npm run docs:screenshots`), with real translations from the Supertext API (in CI with the secret `SUPERTEXT_API_KEY`; the stand-in API, which returns translations for the sample content, only without a key, e.g. in forks), so the guides never show placeholder text. Version reports always go to the stand-in, never the live Commando Center. Use no real customer data, no secrets, no local URLs (show the live API endpoint). Keep the images small (1× scale, cropped to the relevant part), store them in `docs/images/`, give each one descriptive alt text, and regenerate them in the same commit whenever the UI they show changes.

## To-do list (always)

The project's to-do list is the Sheets artifact "Translation Plugins To-Do" (https://claude.ai/artifact/SvaqTuuyuaQwGg66zXKLr9). Read it at the start of a task, add open items you leave behind (for Remy or unfinished session work), and set items you finish to Done.

## Supertext API (v2)

This package uses **Supertext's API v2** (platform API, `https://api-platform.supertext.com/v1/`, workspace keys `st_live_…` as `Authorization: Bearer …`) through the Supertext SDK's `Supertext.Sdk.V2.SupertextClient` (NuGet package `Supertext.Sdk`) (`TranslateTextsAsync` with keyed segments; HTML segments with `tag_handling: html`). There is no Classic (v1) option. Lessons that still apply from v1:

- **Rate limit:** requests per second per key (HTTP 429); the SDK retries. Languages are translated one after the other.
- **Rich text:** one segment per field with formatting and links as inline tags; never one segment per formatted run.
- **Languages:** only codes Supertext lists (the SDK's `Languages`): the mapping (keyed by content language code name), else an exact match of the culture format, else the SDK default, else `unsupported_language` (nothing sent). See `docs/DEVELOPER.md` → *Language codes*.

## Xperience by Kentico specifics

- The root namespace contains `Kentico`: inside it, `Kentico.Xperience.…` qualified names resolve to `Supertext.Kentico.Xperience.…`. Use `using` directives at the top of the file (or `global::`).
- Code in `Core/` has no Xperience dependency and is unit-tested; `Services/` and `Admin/` use Xperience. Keep logic in `Core/` where possible.
- Build against both the oldest supported and the newest Xperience: `dotnet build src/Supertext.Kentico.Xperience.Translation -p:KenticoVersion=31.0.0` and `-p:KenticoVersion=31.*` (CI does both). Some APIs exist only in newer refreshes (e.g. `IInfoProvider<UserInfo>.Get(int)`, `AddSuccessMessage(text, asHtml)`); stick to what 31.0.0 has. Methods can also change signature in later refreshes and then fail at runtime (`MissingMethodException`): `scripts/check-xperience-api.sh` (CI, `31.*` job) checks this; route such calls through `Services/XperienceCompat.cs`.
- Decompile Kentico's assemblies with `ilspycmd` to see how AIRA's translation and the system pages work (`Kentico.Xperience.Admin.Base`: `ContentItemTranslationDataRetriever`, `ContentItemTranslateLanguageVariantService`, `ContentItemProperties`).
- UI texts: `SupertextResources*.resx` (en, de, fr, it), keys `supertext.…`; `LocalizationTests` checks them. New or changed strings get all four languages in the same commit.
- The Supertext SDK is the NuGet package `Supertext.Sdk` (namespaces `Supertext.Sdk.V1`, `.V2`, `.Files`; since December 2026, no copy in the repo): fix the SDK in Supertext-API-SDK-Guide, release it, then raise the `PackageReference` version. Plugin Health is still bundled in `lib/supertext-plugin-health/` (namespace `Supertext.Kentico.Xperience.Translation.PluginHealth`): never edit it, fix it upstream, then `scripts/vendor-plugin-health.sh`. Its `config.json` must stay embedded (the vendor script copies it).
- Demo: `demo/` (Dancing Goat generated from Kentico's template at build time + `demo/overlay/`), Railway service *Kentico CMS* with SQL Server as its own service. No E2E yet. See `docs/DEVELOPER.md` → *Demo and end-to-end tests*. Local Docker builds in a session need the session CA in the SDK image and `--network host --build-arg HTTPS_PROXY=…`; prune the build cache afterwards (the image is about 5 GB).
