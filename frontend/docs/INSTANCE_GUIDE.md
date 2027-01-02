# CMS instance guide

How to build a client site on the CMS. An **instance** is a small repo (start from the GitHub template
`trainpaths/cms-starter`) that imports the CMS and adds only what is specific to the client: its blocks, page
templates, component overrides, theme and configuration. The CMS itself (admin, editor, public site renderer, API)
stays in `trainpaths/cms` and is upgraded by bumping one version.

This file ships inside the package: `node_modules/@trainpaths/cms/docs/INSTANCE_GUIDE.md`.

## What comes from where

| Part | Comes from | Instance controls |
|------|------------|-------------------|
| Admin SPA, block editor, public site app | `@trainpaths/cms` (source package, git tag) | blocks, templates, overrides, theme |
| Renderer (server-side rendering of public pages) | built in the instance (its SSR bundle contains the instance's blocks) | nothing extra |
| API (.NET) | prebuilt image `ghcr.io/trainpaths/cms-api:<version>` | `cms.config.json` (copied into the image) |
| Database, media storage | Postgres + SeaweedFS (S3) containers | `.env` |

**One version for both**: the package tag and the image tag must match (`v1.4.0` ↔ `1.4.0`); they share the API
contract.

## Instance repo layout

```
cms.config.json        instance config, read by the API (see below); "$schema" gives editor autocompletion
package.json           "@trainpaths/cms": "github:trainpaths/cms#vX.Y.Z&path:/frontend", "@trainpaths/nb-ui" (the tag
                       the CMS's peerDependencies name: pnpm doesn't install git packages as sub-dependencies), vue,
                       pinia, vue-router, vite, tailwindcss, typescript, vue-tsc
vite.config.ts         plugins: [cms()]   (import { cms } from '@trainpaths/cms/vite')
tsconfig.app.json      "extends": "@trainpaths/cms/tsconfig.json" (vue-tsc also type-checks the package source)
index.html             admin SPA shell → src/main.ts
public.html            public page template: keep <!--app-head-->, <!--app-html-->, <!--app-state--> and
                       <script type="application/json" id="__STATE__">; <html lang> is set at build time from the config
src/main.ts            import './style.css'; createAdmin()          from '@trainpaths/cms/admin'
src/entry-client.ts    import './style.css'; hydratePublic()        from '@trainpaths/cms/public/client'
src/entry-server.ts    export { render }                             from '@trainpaths/cms/public/server'
src/style.css          @import '@trainpaths/cms/style.css'; + the site theme
src/blocks/<name>/     instance blocks
src/templates/<name>.vue   template pages
src/overrides/<Name>.vue   component overrides (nb-ui components: src/overrides/ui/<Name>.vue)
src/locales/<code>.json    UI strings: reword the CMS's, add your own (see Languages)
Dockerfile, compose.yaml, .env.example
```
Build: `vue-tsc -b && vite build && vite build --ssr src/entry-server.ts --outDir dist-ssr`.

## `cms.config.json`

Validated strictly when the API starts: an unknown key or invalid value stops it with a message naming the problem.
No file = defaults. Full schema: `node_modules/@trainpaths/cms/cms.config.schema.json`.

```jsonc
{
	"$schema": "./node_modules/@trainpaths/cms/cms.config.schema.json",
	"publicAuth": false,                 // customer accounts (/login, /register, /user/*...); off: screens + API gone
	"newsletter": { "enabled": false },  // signup, email series, an email per new post (see Newsletter)
	"site": {                            // set by cms() at build time: rebuild the frontend
		"lang": "de-CH",                   // language(s), see Languages
		"titleSeparator": "|"              // "Contact | Firm" (the default), see Page meta
	},
	"blocks": { "exclude": ["list"] },   // built-in blocks hidden from the inserters
	"theme": {                           // site palette (see Theme; set by cms() at build time: rebuild the frontend)
		"colors": { "primary": "#0f766e", "accent": "#f59e0b", "light": "#f3f4f6" }
	},
	"editor": { "canvasWidth": 768 },    // full-width pages: the canvas is never laid out narrower (see below)
	"siteConfig": {                      // what the owner fills in under Configuration (see Site config)
		"fields": [{ "key": "vatId", "label": "VAT ID" }],
		"groups": [{                       // core socials (instagram, linkedin, facebook) replaced by this one
			"key": "socials", "label": "Social media", "allowCustom": false,
			"presets": [
				{ "key": "instagram", "label": "Instagram", "type": "link" },
				{ "key": "xing", "label": "XING", "type": "link" }
			]
		}]
	},
	"pageFields": [                      // per-page settings your code reads (see Page fields)
		{ "key": "footer", "label": "Footer", "type": "select",
		  "options": [{ "value": "rich", "label": "Rich" }, { "value": "slim", "label": "Slim" }],
		  "default": "rich" }
	],
	"pages": [                           // seeded pages; omitted = Home, Privacy Policy, Legal
		{ "slug": "home", "title": "Home", "blocks": [] },
		{ "slug": "privacy-policy", "title": "Privacy Policy", "footer": true, "blocks": [] },
		{ "slug": "legal", "title": "Legal notice", "template": "legal", "footer": true, "fields": { "footer": "slim" } }
	]
}
```

**Editor canvas**: by default the editor shows blocks in the core page's reading column (max 768px), as the core
`PageContent` renders them. If your `PageContent` override renders full-width pages (blocks with their own
containers), set `editor.canvasWidth`: the canvas then uses all the space
between the sidebars and, when that is narrower, lays the page out at the given width and zooms it down to fit, so container
queries (`@md:`…) see at least that width while editing. Zoomed text is smaller than on the site, so set the **narrowest**
width your blocks still look right at (e.g. your `md` breakpoint, 768), not the desktop width: on common windows the canvas
is wider than that, unzoomed, and text has its real size. Phones edit at their real width. Layouts that do put the blocks in a
column (a `PostContent` override, a template with its own `max-w-*`) need no setting: the editor renders the page's layout
invisibly with one stand-in block of an unknown type and gives the blocks the width it gets there. So a layout must cope with
`config: null`, empty `title` and `media`, as the admin preview's do; one that fails or shows no blocks gets the whole canvas.
On desktop the editor header's phone button (mobile view) shows any page at 390px, unzoomed, the way a phone
lays it out: check your blocks' small-screen layout there.

**Pages**: seeded published, all of them on a fresh install, locked/template pages again on every start when missing.
- `template`: rendered by `src/templates/<template>.vue` (implies `locked`).
- `locked`: slug fixed, page can't be deleted (the site's code links to it).
- `editable: false` (template pages only): the template renders everything. The admin's Pages list leaves the page out
  and the editor doesn't open it (title and fields come from this config); menus can still link to it.
- `footer`: linked in the public footer while published, in config order.
- `blocks`: initial content (`{ id, name, attributes, innerBlocks }`), seeded once.
- `fields`: initial page field values (see Page fields), seeded once.
Page flags are looked up by slug: removing a page from the config just unlocks it.

## Blocks

Same folder format as the built-ins (`node_modules/@trainpaths/cms/src/lib/web-editor/blocks/`, e.g. `heading`):
```
src/blocks/callout/
  block.json        { "name": "callout", "title": "Callout", "category": "text", "description": "...",
                      "supports": { "width": true, "backgroundColor": ["primary", "light"], "textColor": true } }
  index.ts          export default defineBlock(meta, { icon, attributes: { text: { type: 'string', default: '' } },
                      edit, settings? })
  CalloutEdit.vue   editor UI, props { block }
  CalloutView.vue   public render, props { block }
  CalloutIcon.vue   inline SVG, stroke="currentColor"
  CalloutSettings.vue   optional right-sidebar panel
```
- Edit side imports from **`@trainpaths/cms/editor`** (`defineBlock`, `useBlockAttribute`, `useBlockText`, `RichTextAttribute`, `useSelection`,
  `InlineToolbar`, `ToolbarDropdown`, `SettingsSection`, `BlockList`, `MediaActions`, `MediaField`, `TextField`,
  `useAutoResize`, types). The View imports from **`@trainpaths/cms/site`** only: it is server-rendered and shipped to visitors, the
  editor barrel would drag the editor into the public bundle.
- **Text on the canvas**: `<TextField v-model="title" tag="h2" class="…" placeholder="…" />` with the element and classes of
  your View. It edits inside that element, so your typography rules (`.site-theme h2`) apply and the text wraps as on the
  page; a bare `<input>` or `<textarea>` gets neither. `multiline` allows line breaks; `prefix` / `suffix` (e.g. `«` `»`) are
  shown, not stored.
- **Explanations in settings** go behind an info icon, not into lines of text: `<SettingsSection title="…" info="…">`, or
  `<FormField label="…" info="…">`. Settings use nb-ui (`@trainpaths/cms/ui`): `FormField` with `Input`, `Textarea`, `Select`;
  `Checkbox label-position="start"` (label left, box right).
- Rules for one page layout only (`.my-column .rich-text`) don't reach the canvas, it has no such wrapper: the canvas column
  carries `data-page-kind` (`page`, `post`) and `data-page-template`, add them to the selector
  (`[data-page-kind='post'] .rich-text`).
- Write attributes only through `useBlockAttribute` (undo history and autosave depend on it).
- Text visitors read: mark it `translatable: true` in `attributes` (`text: { type: 'string', default: '', translatable:
  true }`) and edit it with `const { value: text, original } = useBlockText(() => props.block, 'text')`: on a localized
  site `text` is the edited language's value, `original` the default's while translating (`:placeholder="original ||
  '…'"`). Stored translations of attributes that aren't `translatable` are dropped on the next save. The editor
  flags a translation outdated when the default text changes afterwards (amber ring on the block); nothing to do in
  your block. Views and
  templates get plain, already localized `attributes` and
  `page` (title/meta in the page's language).
- **Rich text** (paragraphs, headings, bold, italic, underline, links, alignment, dividers) in your own block:
  attribute `body: { type: 'richText', default: '', translatable: true }`; in the Edit
  `<RichTextAttribute :block="block" attribute="body" placeholder="…" />` (text, formatting in the block's toolbar,
  translation, undo); in the View `<RichTextView :doc="toRichText(block.attributes.body)" />` (both from
  `@trainpaths/cms/site`; nothing without text). The value is a typed document, `''` or a plain string (seeds may write
  one: blank line = new paragraph), so read it only through `toRichText`. Styles: class `rich-text` (`@layer components`: plain
  rules in the site's `style.css` win); add `rich-text-inherit` to show the block's text colour on headings too.
- Attribute values: string, number, boolean or a rich text document (the API rejects anything else). Repeating content = inner blocks
  (`allowedBlocks` + `<BlockList>` / `<ViewBlockList>`). Images: the `mediaId` attribute (one per block), see Images.
- Links from an attribute: `:href="safeHref(url)"` (from `@trainpaths/cms/site`), the API stores any text;
  `javascript:` and the like become `#`.
- Edit and View look the same: same root padding class (`p-16`), container-query variants only (`@md:`, never `md:`).
- Views: no `window`/`document` in setup (server-rendered; check the browser console for hydration warnings).
- A folder whose `block.json` uses a built-in's `name` **replaces** that block (only `block.json` + `*View.vue` =
  replaces just its public view). New block folders need a dev server restart.
- Example: `playground/src/blocks/callout/` in the CMS repo.

## Images

The CMS makes resized WebP versions (320, 640, 960, 1280, 1920 px, never larger than the upload) of every JPEG, PNG and
WebP. Show images with **`<MediaImage>`** (`@trainpaths/cms/site`) instead of `<img :src="media.url">`, and visitors download
one about as large as it is shown:
```vue
<script setup lang="ts">
import { MediaImage, useMediaImage, type BlockInstance } from '@trainpaths/cms/site'
const props = defineProps<{ block: BlockInstance }>()
const { asset, alt, priority } = useMediaImage(() => props.block)
</script>
<template>
	<MediaImage :media="asset" :alt="alt" :priority="priority" sizes="(min-width: 768px) 400px, 100vw" class="w-full" />
</template>
```
- `media`: a `MediaRef` (`useMediaImage().asset`, `config.logo`, a post's `hero`, `useMediaStore().get(id)` for page fields and
  `heroMediaId`); nothing is rendered for null. Class, style and listeners go to the `<img>`.
- **`sizes`: how wide the image is shown**, as in the HTML attribute (window widths, not container widths). Too small =
  blurry, missing (= `100vw`) = larger downloads than needed. An image cropped by `object-cover` in a box taller than itself is
  shown wider than the box: name that width.
- `fit` instead of `sizes` for an image that keeps its own size up to a box, like a logo with `max-h-40 max-w-160`: `:fit="[160, 40]"`.
- Lazy by default; `eager` for what is visible right away, `priority` (eager + `fetchpriority="high"`) for the page's first
  large image only.
- The `<img>` gets the upload's `width`/`height`, so the browser reserves the space. CSS decides the shown size as before
  (`height: auto` is the default); an image sized by neither width nor height in CSS now follows these attributes: use `fit` or `w-auto`.
- Own markup (`<picture>`, backgrounds): `imageAttrs(media, sizes)` returns `{ src, srcset, sizes, width, height }`.
- The original is public too (`media.url`): uploads of JPEG, PNG and WebP are stored without their metadata (GPS position, camera,
  author, texts). Orientation and colour profile stay. GIF and AVIF keep theirs.
- GIFs, animations and AVIF are served as uploaded, and so is media the CMS hasn't resized yet: right after an upgrade or a
  restored backup it does so in the background, then the pages update by themselves.
- A `PageContent` / `PostContent` override calls `providePageImages({ contentWidth: 768, blocks: () => props.blocks })` in setup:
  the widest its block column gets in px (the built-in image, card and posts blocks derive their `sizes` from it; without the
  call they assume the window's width) and the blocks whose first image may load first (leave `blocks` out below a hero image).
  Your blocks read it with `usePageImages().contentWidth` and `columnSizes(contentWidth, 0.5)`.

## Template pages

`src/templates/<name>.vue`, for pages whose config entry says `"template": "<name>"`. Props: `page` (title, slug,
blocks, media, ...) and `config` (the site config, see below). Typical: wrap the default layout and add data:
```vue
<script setup lang="ts">
import { PageContent, SiteConfigEntry, filledEntries, firmName, mainHeading, type TemplateProps } from '@trainpaths/cms/site'
const props = defineProps<TemplateProps>()
</script>
<template>
	<PageContent :title="mainHeading(page, config)" :blocks="page.blocks" :media="page.media">
		<template #after>
			<p>{{ firmName(config) }}</p>
			<p v-for="e in filledEntries(config, 'contact')" :key="e.id">{{ e.label }}: <SiteConfigEntry :entry="e" /></p>
		</template>
	</PageContent>
</template>
```
`PageContent` has `before` / `after` slots around the owner's blocks; a template may also render everything itself
(then set `"editable": false`). `title` is the page's invisible h1; `title=""` leaves it out when the template shows an
h1 itself (one h1 per page). A missing template file falls back to the default layout (console warning).

## Posts

A **post** is a page of kind `post` (admin → Posts, "+ New Post"): same slugs and URL (`/{slug}`), draft/publish,
translations and tags as a page, but a **fixed layout**: hero image, title, publish date, tags, then its
blocks (the editor offers only text, heading, list, image and link blocks in a post). **Tags are the categories** post lists
filter by.
- Public layout: `PostContent.vue` (props `page`: `title`, `blocks`, `media`, `heroMediaId`, `tags`,
  `publishedAt`; slots `before`/`after`), picked by `PageView` for posts. Override it for the site's own post look
  (stable). A post with a `template` in the config renders with the template instead.
- **Text**: the Text block (`RichTextView`; "Heading 1-3" are `h2`-`h4`). Its look: class `rich-text` (`@layer components`, so
  rules in the site's `style.css` win).
- **External posts** ("+ External Post"): a card that leads to another website. No page, no editor, no footer: image, link, title,
  description, published and tags are edited in a modal in the posts list. They are in the same post lists with
  `externalUrl` set, and `/{slug}` answers 404: **a list of your own must link to `post.externalUrl` when there is one**.
  `postLink(post)` picks the link for every post (external: in a new tab):
  `<component :is="postLink(post).is" v-bind="postLink(post).attrs">`. The built-in `posts` block and the new-post email do. The modal edits the default
  language's title and description.
- Post lists: every published post reaches the public app with the page state (`posts`, newest first: `title`,
  `slug`, `hero` (a `MediaRef` for `<MediaImage>`, or null), `description` (meta description, else the first paragraph of its text, 200 characters at most), `tags`,
  `publishedAt`, `externalUrl` (external posts, else null)), so lists are server-rendered without a request. Read them reactively with
  `usePublicPostsStore().posts`, select with `filterPosts(posts, { tags, limit })` (tags: any of, normalized;
  `parseTags('news, events')` for a text setting), dates with `postDate(publishedAt, tag)` (UTC: server and browser
  agree). The HTML carries them only when something on the page read `posts` while it was rendered; read later (a search
  opened by a click), they load by themselves. In the admin (editor canvas, preview) the store isn't seeded: call
  `usePublicPostsStore().ensure()` in `onMounted` (views too; it does nothing when seeded). Opening a page in the editor or the preview marks the list
  stale, so posts published since appear without a reload. All from `@trainpaths/cms/site`.
- Built-in **`posts` block**: cards (hero, date, title, description → the post), settings `tags` (any of; empty = all)
  and `limit` (0 = all). Replace its view (`src/blocks/posts/` with `block.json` + `PostsView.vue`) or write your own
  list block on the store.
- Any change a card would show (publish/unpublish, the live title/hero/description/slug, a published post's tags)
  re-renders every page, like a menu change. `GET /api/public/posts?lang=&tag=&limit=` serves the same list.

## Page fields

Per-page settings the CMS doesn't know (which footer a page shows, an image for it, a flag): declare them in
`pageFields` and read them in your templates and overrides.
- Each field: `key` (camelCase), `label`, `type` (`text`, `image` = a media id, `checkbox` = `'true'`/`'false'`,
  `select` with `options: [{ value, label }]`), optional `hint`. The editor shows them in the page settings, those with
  the same `group` in a section of that name, the others under "More settings"; they are content (saved with the page, live once published, part of "unpublished changes",
  export/duplicate).
- Read `page.fields.<key>` (`TemplatePage.fields`, empty values absent: your code picks the default, e.g. by
  `page.kind`). Image fields' media are in `page.media`. `SiteHeader` and `SiteFooter` get the shown page as `page`
  (null on not-found and customer screens).
- `default` (select, checkbox; `postDefault` for posts, where it differs): what your code takes an empty value for. The
  editor shows it for pages without a value, and a select then has no "None". It isn't filled into `page.fields`: your code
  still picks the same default. A checkbox without one is off.
- Labels in the admin's languages: `pageFields.<key>.label` / `.hint` / `.options.<value>` / `.group` (on the group's first field) in `src/locales/`. Values
  aren't translated per language. Removing a field or option from the config drops its stored values on read.
- Example: `playground/src/overrides/SiteFooter.vue` (`footerNote`) in the CMS repo.

## Overrides

`src/overrides/<Name>.vue` replaces the package's `<Name>.vue` wherever the CMS uses it (resolved by `cms()`; restart
the dev server after adding/removing one). Wrap the original instead of copying it:
```vue
<script setup lang="ts">
import Base from '@trainpaths/cms/src/components/SiteFooter.vue'
</script>
```
**Stable override points** (renamed or re-propped only in a breaking release: major, or minor while on 0.x):
`SiteHeader.vue` (props `config`, `menu`, `page`), `SiteFooter.vue` (`config`, `page`), `NotFound.vue`, `PageContent.vue` (`title`, `blocks`, `media`, slots
`before`/`after`), `PostContent.vue` (`page`, slots `before`/`after`; see Posts), `NewsletterEmail.vue` (`email`, default slot; see
Newsletter), every block's `*View.vue` / `*Edit.vue` (`block`), and nb-ui components
(`src/overrides/ui/<Name>.vue`). Overriding anything else works, but may break on any upgrade.

**Customer screens** (only with `publicAuth`): `/login`, `/register`, `/forgot-password`, `/reset-password`,
`/verify-email` and the account pages `/user/profile`, `/user/password` belong to the public site, not the admin: same
layout and theme as your pages, server-rendered (stored like pages, re-rendered with menu/site config changes; account
data loads in the browser). Login and register return to the page the visitor came from (`?redirect=/path`, set when
they follow a link to `/login`; only same-site paths). For a signed-in customer the main menu's `/login` item reads
"Account" and links to `/user/profile` (`site/SiteNavLink.vue`: a header override that renders its own links does this
itself). Override them by file name like any component (`Login.vue`, `Register.vue`, `ForgotPassword.vue`,
`ResetPassword.vue`, `VerifyEmail.vue`, `UserProfile.vue`, `UserPassword.vue`; not stable override points). The admin
(`/admin*`) is staff-only: customers who open it land on `/`.

**Users** (admin: Profile → Users): super admins create, edit, block and delete admins; with `publicAuth` every admin also
sees the customer logins and can block them (deleting one takes a super admin). Admins get no emails: a super admin sets a
temporary password, which the admin must change at the next login, also after a forgotten password. **A service of your own
that checks the CMS access token** (`user_type` = `staff`) must also refuse tokens with a `pwd_change` claim: they
belong to someone who has not replaced the temporary password yet. The same goes for `2fa_setup` (two-factor login not set up yet).

**Two-factor login**: every admin needs an authenticator app, set up at the first login; 10 recovery codes replace a lost phone once
each. Critical actions (backups, admins) ask for a fresh code. Lost phone without codes: a super admin resets it under
Profile → Users; the only super admin does it on the server: `docker compose exec api dotnet api-backend.dll --reset-2fa mail@example.com`.
Somebody else may know the password? Change it first: until the new set-up it is enough to log in. Restoring a backup brings back
its 2FA state too.

Header/footer overrides and templates should read the menu and site config **reactively** (the props, or
`usePublicMenusStore().menus.main` / `useSiteConfigStore().config` from `@trainpaths/cms/site`), not copy them once in
setup: after a menu or site config change, pages still waiting for their background re-render refetch both after
loading and update the stores, so the new menu/footer appears right away.

## Languages

`site.lang` is one BCP 47 tag (`"de-CH"`: a German site, admin included) or several:
```jsonc
"site": { "lang": { "default": "en-US", "localization": ["de-CH", "fr-CH", "it-CH"] } }
```
A language's **code** is its primary subtag (`de-CH` → `de`): one per code (`en-US` + `en-GB` is an error). The tag
goes into `<html lang>` and date/number formats (`de-CH`: 27.10.2026, 1’000), the code names message files and the
`cms_lang` cookie. `cms()` reads the list at build time (rebuild after changing it; the dev server restarts).

- **UI strings** (admin, editor, customer screens, header/footer labels, not-found) ship in English, German, French
  and Italian (vue-i18n). Missing strings fall back to English.
- **Admin**: opens in the language of the `cms_lang` cookie, else the default; the language switch in the admin
  navigation and on the admin login changes it in place and remembers it.
- **`<LanguageDropdown />`** (`@trainpaths/cms/site`, prop `align: 'start' | 'end'`): nb-ui dropdown of the site's
  languages, each named in itself ("Deutsch", "Français"); renders nothing on a single-language site. The default
  `SiteFooter` shows it on a localized site; place it elsewhere in a `SiteFooter`/`SiteHeader` override or a template. `LANGUAGES`, `DEFAULT_LANGUAGE`, `IS_LOCALIZED`, `languageLabel`
  and `useLanguageSwitch()` (current language + `change(code)`) are exported too.
- **Public site**: every page and customer screen exists once per language: `/about` (default), `/de/about`,
  `/de` (German home), `/de/login`. Each is rendered in its language (UI strings + the page's translated title, meta
  and block text; untranslated text falls back to the default language) with `hreflang` alternates.
- **Content**: the owner picks a language in the editor header (or the Page tab's "Translations", with untranslated
  counts) and types that language's text into the same blocks; structure, images and colours are shared. Menu labels,
  site config values, media alt text and slugs stay single-language.
- **DeepL pre-fill** (optional): set `DEEPL_API_KEY` for the api container (compose: `Translation__DeepL__ApiKey:
  ${DEEPL_API_KEY:-}` in its `environment`; keys ending in `:fx` use the free API). The editor then offers "Translate
  missing fields" for the language being edited; the owner reviews and publishes as usual. **Privacy**: the page text
  is sent to DeepL. The Pro API doesn't store it; the free API may use it to train. Tell the site owner before you
  set a key. Billing is per translated character. The switch loads the same page in the
  chosen language and remembers it; unprefixed URLs then redirect to that language. Router links (`RouterLink`,
  `router.push`) get the prefix automatically; code that builds hrefs itself must use `localePath(path, code)`
  (`@trainpaths/cms/site`). Language codes can't be page slugs on a localized site (`/de` is the home).

**Your own strings**: `src/locales/<code>.json` (`en.json`, `de.json`...) is deep-merged over the CMS's messages:
reword any CMS string by its key (see `node_modules/@trainpaths/cms/src/locales/{public,admin}/en.json`), add keys for
your blocks and templates (`useI18n()` / `$t('mysite.title')` from `vue-i18n`), or add a language the CMS doesn't ship.
Messages use vue-i18n syntax: `{name}` placeholders, `one | many` plurals, `{'@'}` for a literal `@`.
Block titles/descriptions and site config labels are translated by key when a message exists:
`blocks.<name>.title` / `.description`, `siteConfig.fields.<key>`, `siteConfig.groups.<key>`,
`siteConfig.entries.<group>.<key>` (a label your config renamed keeps your wording unless you add messages for it).

## Theme

**Palette** (`cms.config.json` → `theme.colors`, key → hex or colour function like `oklch(...)`): the only text and
background colours the editor offers (no custom colours; none configured = no swatches). `cms()` writes each one as
`--color-<key>` on `.site-theme` into `index.html` + `public.html` (it outranks `.site-theme` rules in `style.css`), so a
nb-ui token key (`primary`, `accent`, `white`...) also recolours the site's components. Blocks store the key and render
`var(--color-<key>)`: changing a value recolours existing content; removing a key leaves those blocks uncoloured.
A block can limit its swatches in `block.json`: `"supports": { "backgroundColor": ["primary", "light"] }` offers only
those palette keys (in that order), `true` all of them.
Rebuild the frontend after changing it (the dev server restarts by itself). The palette sets CSS variables only: for
utilities like `bg-brand` in your own blocks, also declare the token in `@theme`.

`src/style.css` (everything else):
```css
@import '@trainpaths/cms/style.css';

@theme {                       /* new tokens → utilities for your blocks/templates (bg-brand, text-brand...) */
	--color-brand: #0f766e;
}

.site-theme {                  /* the public site + the editor canvas; the admin keeps the CMS look */
	--color-primary-dark: #115e59; /* tokens outside the palette */
	--font-sans: 'Inter Variable', sans-serif;
}
```
- Tokens: nb-ui's (`--color-primary`, `-primary-dark`, `-secondary`, `-accent`, ... `--font-sans`, `--nb-rounded`);
  spacing unit is 1px (`p-16` = 16px).
- Fonts: self-host them (e.g. `@fontsource-variable/inter`, imported in `style.css`): the CSP allows `font-src 'self'`.
- Everything public is same-origin: CSP `default-src 'self'`, images only from the media library. External
  embeds/scripts/fonts are not allowed (yet).

## Site config (Configuration)

The owner fills fixed **fields** (core: `firmName`) and **groups** of entries (core: `contact` with address, phone,
email; `socials` with Instagram, LinkedIn, Facebook links; plus your `siteConfig.groups`). Presets fix an entry's key and type (`text`, `email`, `phone`, `link`,
`address`), the owner may change its title; `allowCustom` lets the owner add own entries; `required` presets can't be removed; `defaults` start a
fresh config. A group or field with a core key replaces the core one.

Read it in templates/overrides (the `config` prop, or `useSiteConfigStore().config`):
```ts
config.fields.firmName                       // string ('' when empty)
firmName(config)                             // the same, trimmed, null-safe
config.groups.socials                        // ConfigEntry[]: { id, key, label, type, value, address, title }
                                             // show `label` (the owner's title, else the preset's), look up by `key`
configEntry(config, 'contact', 'email')      // one entry by key
filledEntries(config, 'contact')             // entries with a value
addressLines(entry.address)                  // ['Main St 1', '12345 Town', 'Germany']
entryHref(entry) / entryText(entry)          // mailto:/tel:/URL, display text
emptyAddress()                               // { street: '', postalCode: '', city: '', country: '' }
```
`<SiteConfigEntry :entry="e" />` renders one entry's value like the footer does (address lines, mailto/tel/link,
text). `<SocialIcon :name="e.key" />` is the platform's icon (Instagram, LinkedIn, Facebook, YouTube, GitHub; others a
globe). All from `@trainpaths/cms/site`. The default footer shows logo, firm name, the contact group, the footer pages and the
filled socials (icon + title, new tab); show other groups by overriding `SiteFooter.vue`.

## Page meta

Owners set a meta title and description per page (editor → Page → Search & sharing). Document title:
"{meta title} | {firm name}", without a meta title "{page title} | {firm name}" (home: just the firm name). `site.titleSeparator`
changes the `|`; a firm name typed into the meta title isn't doubled. The page's invisible h1 and the link-preview title are
the same without the firm name (`mainHeading(page, config)`; posts show their title as h1). Description: meta description, else the first
paragraph. Link-preview image: the page's first image, else the share image from Configuration, resized to at most 1280 px.

## Sitemap and robots.txt

Every site has `/sitemap.xml` (all published pages and posts, every language, last publish date) and `/robots.txt` (allows
everything, names the sitemap; `/admin` isn't mentioned, the file is public). Their URLs use `APP_BASE_URL`, so set it to
the public origin. To replace one, put your own `robots.txt` or `sitemap.xml` into the app's `public/`. The Vite dev
server doesn't serve them.

## Running and deploying

- Dev: the API stack in Docker (postgres, seaweedfs, `cms-api` with your `cms.config.json` mounted at
  `/app/cms.config.json`) + `vite` (dev server renders public pages itself; `/api` proxied to `VITE_API_BASE_URL`).
- Images (see the starter's Dockerfile): **frontend** (nginx with `node_modules/@trainpaths/cms/nginx.conf` + your
  `dist/`; it sends `/`, single-segment paths, `/user/*` and their language-prefixed forms (`/de/about`) to the API's
  HTML endpoint, `/robots.txt` + `/sitemap.xml` to its sitemap endpoints, and every other address that isn't a file to its
  not-found page (404; only `/admin/…` falls back to `index.html`): keep that in a custom config, and take the package's new `nginx.conf` when you upgrade), **renderer** (Node: `server/render-server.js` + `template.js` from the package, `dist/public.html`,
  `dist-ssr/`; run from that directory), **api** (`FROM ghcr.io/trainpaths/cms-api:<version>` +
  `COPY cms.config.json /app/`).
- Environment: the CMS repo's `.env.example` lists every variable (DB and its app role, JWT key, 2FA key, S3 keys, SMTP, first admin).
- **Network** (the starter's `compose.yaml`): postgres + seaweedfs on an internal `backend` network (only the api joins
  it; seaweedfs's master/filer ports have no auth). Only the frontend publishes a port, on **127.0.0.1** (Docker
  ports bypass ufw). The api port for the Vite dev proxy lives in `compose.override.yaml`, which `docker compose`
  loads automatically; servers skip it with `COMPOSE_FILE=compose.yaml` in `.env`. Serve the site through a reverse proxy on the host
  (TLS) → `127.0.0.1:FRONTEND_PORT`, which must set X-Forwarded-For (Caddy does by default): the CMS `nginx.conf`
  trusts it from the Docker gateway (`172.16.0.0/12`) so rate limits see each visitor's IP. nginx compresses, the proxy
  doesn't have to. An nginx config of your own needs `gzip_proxied any`: Caddy sends `Via`, and nginx compresses nothing then.
- **API address**: `nginx.conf` looks `api` up through Docker's DNS while running, so the api container can be recreated
  alone. It has to be named `api` on the frontend's network. Own locations: `proxy_pass http://cms_api;`.
- **Logs**: cap them in the compose file (`logging: { driver: json-file, options: { max-size: 10m, max-file: "5" } }`
  per service), Docker's default grows without limit.
- **Hardening**: every service `security_opt: [no-new-privileges:true]` + `cap_drop: [ALL]`; postgres and seaweedfs
  add back `CHOWN, DAC_OVERRIDE, FOWNER, SETGID, SETUID` (their entrypoints fix data-dir ownership as root, then drop
  to their user), `backups-init` adds `CHOWN`. A service you add: same baseline, add back only what it needs.
- **Backups** (super admins: Profile → Backups) are written to `/backups` in the api container. Mount it, or archives
  vanish with the container: `- ${BACKUP_DIR:-./backups}:/backups` on the api service, plus
  `Backup__HostPath: ${BACKUP_DIR:-./backups}` so the admin can show the host folder. The api runs as uid 1654 and
  Docker creates a missing folder as root, so the starter adds a one-shot `backups-init` service (`busybox`,
  `chown 1654:1654 /backups`, api `depends_on` it with `service_completed_successfully`). Keep `backups` in
  `.gitignore` and `.dockerignore`. Copy archives off the server (download, or sync the folder). The api image
  ships the PostgreSQL 19 client tools for this; with a managed Postgres the DB user must own the `public` schema.
- **Database roles**: the api must not connect as the Postgres superuser (`POSTGRES_USER`), because restoring a backup runs the
  SQL in it: a crafted one could start programs in the database container. The one-shot `db-init` service (your api image,
  `command: ["--setup-database-role"]`, on the `backend` network) creates the api's role from `DB_APP_USER` / `DB_APP_PASSWORD`, hands it the
  existing tables and runs again at every start. Copy the service, the api's `ConnectionStrings__Postgres` and its
  `depends_on: db-init` from the CMS repo's `compose.yaml`. Managed Postgres: leave `db-init` out and use a normal role
  that owns `public`.

## Newsletter

Off by default. On: a **Newsletter** tab in the admin, a **Newsletter signup** block, and the API sends the emails itself.

```jsonc
"newsletter": {
	"enabled": true,
	"confirmSignup": false,  // true: a signup counts once the link in a first email was opened (double opt-in)
	"series": true,          // the owner's emails, one after the other from the signup on
	"postEmails": true       // an email per newly published post; the owner can switch it off in the admin
}
```

To switch it on:
1. The config above. Without the key nothing changes: no tab, no block, the API answers 404.
2. Export the email renderer in `src/entry-server.ts`: `export { render, renderEmail } from '@trainpaths/cms/public/server'`.
3. Set `SMTP_*`, `EMAIL_FROM`, `EMAIL_FROM_NAME` and `APP_BASE_URL` (the links in the emails). Without SMTP nothing is sent
   or marked as sent, the admin says so; waiting emails go out once it is there. An SMTP login needs a server with TLS.
4. Take the package's current `nginx.conf` if you keep your own (`/api/newsletter` allows bigger bodies).

`confirmSignup: false` puts whoever types an address on the list. Many countries (e.g. Germany, Austria) expect
proof of consent: check what applies to the site.

**Behaviour**: the first email of the series goes out right after the signup, the next ones every x days (admin). A post is
announced 5 minutes after it was published **for the first time**; publishing it again or renaming it sends nothing.
A refused address is tried again for 3 days, then gets nothing more. Unsubscribing deletes the address. Emails, subscribers
and settings are part of the backups: **a restore brings the backup's list back**, including people who unsubscribed
since. Switching the newsletter off keeps the data. An email your design can't render (it throws) is logged by the api and
tried again every hour; other emails go out meanwhile.

**Export**: "Export all as CSV" above the subscribers downloads the whole list, also while searching: `email`, `language`,
`signed_up`, `status` (`active`, `unconfirmed` = never opened the confirm link, `refused` = the mail server refuses it). Only
write to the `active` ones. An address starting with `=`, `+` or `-` gets a `'` in front, so that no spreadsheet runs it as a formula.

**What a site can change**
- **Email design**: `src/overrides/NewsletterEmail.vue`, for all emails and around the text editor in the admin (the default slot is
  the text: keep it). Prop `email`: `NewsletterEmailContent` (`kind` `series`|`post`|`confirm`, `subject`, `body`, `action` = button,
  `post`, `unsubscribeUrl`, `baseUrl`, `config`, `lang`). Mail clients need tables, inline styles, px and PNG/JPEG images with
  absolute addresses. From `@trainpaths/cms/newsletter`: `EmailText` (the rich text; `styles` replaces the inline styles
  of single elements), `emailLinks`, `emailLogo`.
- **Signup form**: replace `NewsletterView.vue`, add an own block named `newsletter`, or build a form anywhere with
  `useNewsletterSignup()` from `@trainpaths/cms/newsletter` (`enabled`, `email`, `website` = hidden bot trap, `status`, `error`,
  `confirmationNeeded`, `submit`). A block named `newsletter` is only offered in the editor while the newsletter is on.
- **Link pages** `/newsletter-confirm`, `/newsletter-unsubscribe`: `NewsletterConfirm.vue`, `NewsletterUnsubscribe.vue` (not stable
  override points). Both slugs are reserved, also with the newsletter off.
- **Texts**: `newsletter.*` in `src/locales/<code>.json`. They aren't in every visitor's download: an own component that shows
  the CMS's `newsletter.*` texts calls `useNewsletterMessages()` first (`useNewsletterSignup()` does).
- Import from `@trainpaths/cms/newsletter` only in code that loads on demand (`defineAsyncComponent`), else every visitor downloads it.
- **Pace** (environment of the api): `Newsletter__BatchSize` (40), `Newsletter__BatchIntervalSeconds` (60),
  `Newsletter__PostDelayMinutes` (5); signups per visitor `RateLimiting__Newsletter__PermitLimit` (5) per
  `RateLimiting__Newsletter__WindowSeconds` (600).

## Upgrading

1. Read the release notes between your version and the target (GitHub releases of `trainpaths/cms`); a breaking
   release lists what breaks (config keys, override points, block contract, entry stubs). The CMS is pre-1.0: on
   0.x a **minor** bump (0.3.x → 0.4.0) may break, patches don't; from 1.0.0 only majors do.
2. Bump **both**: the package tag in `package.json` and the API image tag (and `@trainpaths/nb-ui` to the CMS's
   `peerDependencies` value), then `pnpm install`. Instances from `trainpaths/cms-starter` do all of this with
   `pnpm bump-cms [X.Y.Z]` (default: latest release; also checks the tag and image exist).
3. `pnpm build`; fix type errors (your overrides/blocks are checked against the new package source).
4. Back up first (Profile → Backups → Back up now, then download it): the API applies its migrations on start, there
   is no downgrade unless the release says so, and an older CMS refuses to restore a newer backup.
5. **New PostgreSQL major** (the release notes say so; 18 → 19 came with the move to .NET 11): an existing data volume
   does not start under the new server. With the backup downloaded (step 4): set the `postgres` image and its volume
   path in `compose.yaml` to the new major (`postgres:19-alpine`, `pgdata:/var/lib/postgresql/19/docker`;
   `bump-cms` does not touch them), drop the old volume (`docker compose down`, `docker volume rm <project>_pgdata`),
   `docker compose up -d --build`, sign in as the bootstrap super admin from `.env` and restore the backup
   (Profile → Backups → upload it, then Restore; media comes back from the archive too).

**Two-factor login** (since the release with `TWO_FACTOR_KEY`; the api does not start without it): add `TWO_FACTOR_KEY` to `.env`
(`openssl rand -hex 32`) and `TwoFactor__Key: ${TWO_FACTOR_KEY:?}` to the api in `compose.yaml`. Keep a copy of the key apart from the
backups: with another one everybody sets 2FA up again. After the upgrade every admin, signed in or not, must set it up
before anything else opens; do that right away, until then the password alone is enough. A service of your own that checks
CMS tokens must refuse `2fa_setup`. `POST /api/auth/staff/login` answers `{ session, challenge }` now.

Order, for both this and the database role below:
1. Before: back up and download it, ask the admins to save and close the editor (open tabs get errors until they are reloaded).
2. `.env` and `compose.yaml` on the server first, then the new images. Start the new compose file only together with the new images:
   the old api image doesn't know `--setup-database-role`.
3. A server that runs prebuilt images has no `build:`: `db-init` gets the same `image:` as the api there.
4. Your CI: fill `TWO_FACTOR_KEY` and `DB_APP_PASSWORD` in its `.env` too; e2e logins need the second step.
5. Afterwards every admin logs in and sets 2FA up, super admins first.

Back to the old version: old images and old `compose.yaml` together. The migrated database keeps working with them;
the password alone is enough again. Keep the backup from before the upgrade: it is the only one the old version can restore.
It refuses every later one, also those it makes itself after going back (the database keeps the new migrations). Restoring
the one from before loses what changed since; from then on its new backups work again.

**Own database role for the api** (since the release with `db-init`): add `DB_APP_PASSWORD` to `.env` (`openssl rand -hex 32`) and the
`db-init` service to `compose.yaml` (see Running and deploying → Database roles). Existing data stays, the next
`docker compose up -d --build` hands it over. Without it the site keeps running as before and the api logs a warning at start.

**SMTP login only over TLS** (since the release with the newsletter): with `SMTP_USER` set, a server that offers no TLS is
refused instead of getting the password unencrypted. Port 465 is supported.

Changes to the block authoring API that need an edit in your blocks (released as minor versions):
- **Posts have no `richText` field any more**: the update moves each post's text into a Text block in front of its other
  blocks. An own `PostContent.vue` or post template drops its `<RichTextView :doc="page.richText" />`; `ViewBlockList` renders it.
- **The paragraph block is the Text block** (rich text; still named `paragraph`): its `attributes.text` is a document once it was
  edited. A replaced view, override or template that reads it as a string renders
  `<RichTextView :doc="toRichText(block.attributes.text, block.attributes.alignment)" />` instead (from
  `@trainpaths/cms/site`). It brings its own horizontal padding (`px-16`), and its `<p>`s are inside a `.rich-text` element.
- **`useAttributeFallback` → `useBlockText`** (removed; see the release notes for the version): replace
  `const text = useBlockAttribute(() => props.block, 'text', '')` + `const original = useAttributeFallback(() => props.block, 'text')`
  with `const { value: text, original } = useBlockText(() => props.block, 'text')`.
