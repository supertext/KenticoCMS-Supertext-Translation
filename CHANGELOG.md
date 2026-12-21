# Changelog

All notable changes to Supertext Translation for Xperience by Kentico. Format: one section per release, newest first; changes not yet released go under *Unreleased*.

## Unreleased

### Changed

- Version reports and the ping answer name the plugin by its slug, `kenticocms-supertext-translation`: the GitHub repository name in lower case, the identifier Supertext uses for it everywhere (admin plane, platform-api, Plugin Health). It sent `KenticoCMS-Supertext-Translation` before; Plugin Health maps the old name, so the installation keeps its history. Requests to the Supertext API keep their User-Agent.
- "No Supertext account yet?" now links to [platform.supertext.com](https://platform.supertext.com/en/signup), where accounts for API v2 are created.
- The API key links (settings, messages, guides) now point to where API v2 keys are made: [platform.supertext.com → Settings → Integrations → API keys](https://platform.supertext.com/en/settings/integrations). supertext.com → Integrations → API gives Classic API (v1) keys, which this package can't use.
- **Optimise your review** ("A more detailed review with stylistic fixes.") replaces the checkbox *Optimisation (with briefing)*, as on Supertext's platform; the briefing explains "Brief your reviewer on your tone, audience or brand voice", and the price message names the service *Expert review* or *Expert review, optimised*.
- **Expert review** is the new name of the reviewed translation, as on Supertext's platform: the tab *Expert review* ("A Supertext expert checks and corrects your translation"), the button *Order expert review* and the page Configuration → Supertext Translation → *Expert reviews*, in English, German, French and Italian.

## 1.1.0 — 2026-12-09

### Added

- **Reviewed translation:** an AI translation checked by a Supertext linguist (Supertext's Verification, or Optimisation with a briefing), from the new **Supertext review** tab of items and pages: the first click shows price and delivery date per language, the second orders. **Bundled orders:** Configuration → Supertext Translation → **Reviewed translations** → *Order for several items* sends up to 50 Content hub items as one order per language. Deliveries are written into drafts like an AI translation, automatically through a webhook on public https sites, or with **Update status**. New table `Supertext_Review`, created on start. In English, German, French and Italian.
- Supertext SDK 0.8.3 (was 0.8.0), now as the NuGet package [Supertext.Sdk](https://www.nuget.org/packages/Supertext.Sdk), a dependency of this package, instead of a copy compiled into it.
- **Translate tags:** Configuration → Taxonomies → a taxonomy → **Supertext** translates the taxonomy's name and its tags' titles and descriptions from the default language into the chosen languages, so items no longer show default-language tag names ("Some of the selected tags are not translated"). Only missing translations unless *Overwrite existing translations* is on; saved right away (tags have no drafts). Needs *Update* on the Taxonomies application.

### Changed

- The package's page on nuget.org shows only this plugin's description, install command and guides, without the list of all Supertext plugins. New package description: "Translate Xperience by Kentico content into 32 languages with Supertext AI and human translation, right from the administration panel."

## 1.0.0 — 2026-11-30

### Added

- First version of the NuGet package `Supertext.Kentico.Xperience.Translation` for Xperience by Kentico 31 (.NET 10).
- The package shows the Supertext logo as its icon on NuGet and in the NuGet package manager.
- Works on every Xperience 31.x refresh: translating no longer fails with "An error occurred while submitting the data" on 31.11 (a Kentico method the package uses changed its parameters).
- **Supertext tab** on content items (Content hub) and web pages: translates the open language version into the chosen languages with Supertext's API v2. New language versions are created as drafts (other fields and assets copied from the source); with *Overwrite existing language versions*, existing versions get a new draft with the translated texts. Nothing is published.
- Translates the display name and text, long text and rich text fields with *Include in translation* on; skips code, code names, e-mail, links, drop-downs, tags and dates. Rich text keeps its formatting and links. Plain-text translations longer than their field are shortened at a word boundary, and the editor is told.
- **Configuration → Supertext Translation**: *Settings* (API v2 key, encrypted, or `SUPERTEXT_API_KEY` / `Supertext:ApiKey`; form of address; version reports; version with release link; *Check API key*; *Send configuration to Supertext*) and *Language mapping* (a Supertext language per content language, suggestion preselected).
- Version reports, API key check and `GET /supertext/ping` through the bundled Supertext Plugin Health 0.4.0.
- UI in English, German, French and Italian.
- Bundled Supertext SDK 0.8.0 (API v2 client) and Plugin Health 0.4.0.
- Demo: Kentico's Dancing Goat sample site with the package, German (Switzerland) and French (Switzerland) added, demo accounts from `DEMO_*` variables (`demo/`).
