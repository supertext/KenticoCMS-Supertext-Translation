# User guide

For editors. Administrators: see the [installation guide](INSTALLATION.md).

> Screenshots follow once the package's demo installation runs.

## Translate a content item or a page

1. Open the item in **Content hub**, or the page in its **website channel**, in the language you want to translate **from** (the language selector at the top). The Supertext tab always translates the language version you have open.
2. Open the **Supertext** tab.
3. Under **Into**, choose the languages. The languages the item doesn't exist in yet are preselected.
4. Leave **Overwrite existing language versions** off to create only the missing languages. Turn it on to replace the texts of existing language versions too.
5. Click **Translate with Supertext**. A page with a few fields takes a few seconds per language; a long page takes longer. Stay on the page until the messages appear.

You get one message per language:

| Message | Meaning |
| --- | --- |
| *German: draft created (12 texts)* | A new German language version was created as a draft. |
| *German: new draft with the translated texts* | The German version existed; its translated texts are now in a new draft. Its other fields didn't change. |
| *German: skipped, because a language version already exists* | Overwrite was off. Turn it on to replace the texts. |
| *German: not translated. …* | Supertext couldn't translate; the message says why (see [Errors](#errors)). Nothing was changed for that language. |
| *German: … were longer than their field allows and were shortened* | Translations are often longer than the original. Check those fields in the draft. |

## Review and publish

Nothing is published automatically. Switch to the new language in the language selector, check the draft on the *Content* tab (and the *Page Builder* or *Preview* for pages), correct what needs correcting and publish it as usual, or send it through your workflow.

For pages, Xperience creates the URL of a new language version from the translated page name. Check it on the *URLs* tab before publishing.

## What is translated

- The item's **name** (its display name in Content hub and the content tree).
- Every **text**, **long text** and **rich text** field that has **Include in translation** turned on. That is the default; your developers can turn it off per field in the content type (the same switch Xperience's AIRA translation uses).
- **Rich text** is translated with its formatting: bold, italics, links and lists stay where they belong.

Not translated, but copied from the source language into a new language version as they are:

- fields edited as code, code names, e-mail addresses, links, drop-downs, radio buttons, tags and dates,
- numbers, dates, true/false fields, assets (files and images), linked content items and pages, tags (taxonomies). The tags' own names are translated once per taxonomy: see [Translate tags](#translate-tags).

Not handled yet:

- **Linked content items** are not translated along with the item. Open each one (for example a teaser or a product referenced by the page) and translate it on its own Supertext tab.
- **Page Builder widgets** are not translated yet. Pages built entirely with Page Builder get a translated name and fields, but their widgets keep the source texts.

## Translate tags

Tags (Configuration → **Taxonomies**) aren't stored in each item: every tag has one name per language, shared by all items that use it. A tag without a name in a language shows its default-language name there, and Xperience warns *Some of the selected tags are not translated* in the item's form.

1. Open **Configuration → Taxonomies** and the taxonomy (for example *Product category*).
2. Open **Supertext** in the taxonomy's menu (next to the tag management).
3. Under **Into**, choose the languages. The languages in which a tag still has no name are preselected. The texts are always translated from the default language, where Xperience keeps the original tag names.
4. Leave **Overwrite existing translations** off to translate only the names and descriptions that have no translation yet. Turn it on to replace existing ones.
5. Click **Translate with Supertext**.

The taxonomy's name and every tag's title and description are translated. Tags have no drafts: the translations are saved right away and show at once in every item that uses the tags. Change a translation on the tag itself (tag management → the tag → the language's *Title* and *Description*).

| Message | Meaning |
| --- | --- |
| *German: 12 texts translated and saved.* | The names and descriptions were saved. |
| *German: nothing to translate, every text already has a translation.* | Overwrite was off and every text was translated before. |
| *German: … titles were longer than 200 characters and were shortened* | Xperience allows 200 characters for a tag name. Check those tags. |
| *German: translated, but Xperience couldn't save the tags* | Something prevented saving; details are in the event log. |

## Order an expert review

In an **expert review**, a Supertext expert checks and corrects the AI translation, for texts that must be right: the expert corrects the translation (Verification), or, with **Optimise your review**, gives it a more detailed review with stylistic fixes (Optimisation) following your briefing. It is paid per order.

**One item or page:**

1. Open the item (Content hub) or the page (website channel) in the language to translate from.
2. Open the **Expert review** tab.
3. Under **Into**, choose the languages. Each language is a separate order at Supertext.
4. Tick **Optimise your review** for a more detailed review with stylistic fixes (Supertext's Optimisation) and brief your reviewer on your tone, audience or brand voice; unticked, the expert checks and corrects the translation (Verification).
5. Click **Order expert review**. You see the price, word count and expected delivery per language, and the total. **Nothing is ordered yet.**
6. Click **Order expert review** again within an hour, with the same languages and service, to order.

**Several items at once:** Configuration → **Supertext Translation** → **Expert reviews** → **Order for several items**. Choose up to 50 Content hub items, the language to translate from, the languages and the service, then click twice as above. Per language, all items go to Supertext as one order, which costs less than one order per item (Supertext has a minimum price per order). Web pages are ordered on their own Supertext review tab.

When the expert is done, the corrected texts are written into **drafts** of the languages, exactly like an AI translation: review and publish them as usual. On a site that is public over https this happens automatically within seconds of the delivery. Otherwise, or to check, click **Update status** on the item's Supertext review tab or on the **Expert reviews** page.

The tab lists the item's expert reviews; the **Expert reviews** page lists all of them.

| Status | Meaning |
| --- | --- |
| *On its way* | Ordered; the expert is working on it. |
| *Written into a draft* | Delivered and written. A note says if some texts were left out (markup the original doesn't have, or no translation). |
| *Failed* | Supertext couldn't deliver, or the delivery couldn't be written (the note says why). *Update status* tries the writing again. |

| Message | Meaning |
| --- | --- |
| *An expert review into German is already on its way* | Only one open order per item and language. |
| *An optimised review needs a briefing for your reviewer* | Write the briefing, or untick *Optimise your review*. |
| *The price has expired* | More than an hour passed since the price was shown: click again for a new one. |

## Errors

| Message | What to do |
| --- | --- |
| No Supertext API key is set | Ask your administrator to enter one (Configuration → Supertext Translation → Settings). |
| Supertext rejected the API key | Ask your administrator to check the key. |
| … isn't mapped to a Supertext language | Ask your administrator to choose a Supertext language for it (Configuration → Supertext Translation → Language mapping). |
| Your Supertext account has no credit left | Ask your administrator to top up the Supertext account. |
| Supertext can't be reached right now / too many requests | Try again in a minute. |
| Translated, but Xperience couldn't save the draft | The item may be locked by someone else, or in a workflow step you may not edit. |
| This item has no texts to translate | The item has no text fields, or they all have *Include in translation* off. |
| This item doesn't exist in … yet | Switch to a language the item exists in and translate from there. |
| You may not edit this item | You need the *Update* permission for the item. |
