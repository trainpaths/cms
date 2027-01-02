# api-backend

.NET 11 ASP.NET Core + EF Core 11 + Npgsql + JWT Bearer + Swashbuckle.
Feature areas: **auth** (from the template), **pages** (the CMS block editor's storage, + tags), **media**
(uploaded images in S3-compatible blob storage), **site config** (fixed fields + groups shaped by the instance config, logo, icon),
**menus** (navigation trees), **backups** (DB + media archives) and the **instance config** (`cms.config.json` of the client site).
Design decisions behind pages: `claude-context/ARCHITECTURE.md` (repo root).

## Instance config (`Services/Cms/`)
The client site's developer config, baked into its API image (`/app/cms.config.json`; the playground mounts it in
compose.yaml). The API is its **only runtime reader**: the admin gets what it needs from `/api/public/instance`. Exception:
`site.lang`, `site.titleSeparator` and `theme.colors` are applied at frontend build time by the `cms()` Vite plugin (the API still validates them).
```
CmsConfig.cs        records CmsConfig { publicAuth, newsletter { enabled, confirmSignup, series, postEmails }, site.lang (CmsSiteLang { default, localization }: a tag string or the
                    object, CmsSiteLangConverter; CodeOf(tag) = primary subtag, Codes (default first), DefaultCode,
                    IsPrefix(code) = configured non-default code, Resolve(code?) = configured else default), site.titleSeparator, blocks.exclude, theme.colors {key: colour}, pages[], siteConfig } + CmsPageConfig { slug, title, template?,
                    locked, editable, footer, blocks }; IsLocked = locked || template; SiteConfigSchema() (core + instance)
CmsConfigLoader.cs  Load (path = Cms:ConfigPath relative to the content root, default cms.config.json; missing →
                    CmsConfig.Default = DefaultPages + public auth off), Parse (strict JSON: unknown keys fail,
                    `$schema`/comments/trailing commas ok), Validate (slugs via PageSlugs.Validate, unique, title,
                    kebab template, editable:false needs a template, blocks via PageBlocks.Validate, exclude names, lang tags (localized:
                    unique codes, no code equal to a PageSlugs.Reserved entry or configured page slug),
                    theme colour keys kebab + values hex/colour function (ColorPattern, mirrors frontend/server/theme.js),
                    site config keys camelCase + unique, defaults/required ⊆ presets) → InvalidOperationException listing problems
SiteConfigSchema.cs SiteConfigSchema + ConfigFieldDef/ConfigGroupDef/ConfigPresetDef + CoreSiteConfig (firmName, contact): see Site config
DefaultPages.cs     the default config's pages (see Pages)
FeatureGateAttribute.cs  base + `[PublicAuthGate]`, `[NewsletterGate]`: controller answers 404 unless the config has it on (endpoints stay in OpenAPI;
                    [Authorize] middleware runs first, so protected ones answer 401 to anonymous callers)
PublicInstanceController    GET /api/public/instance → InstanceConfig(publicAuth, excludedBlocks, siteConfig schema)
```
- Singleton, built lazily (test overrides apply) and resolved right after `Build()`: an invalid file stops startup.
- **Page flags are derived by slug** (`cms.Page(slug)`), never stored: no migration, removing a page from the config
  unlocks it. Keep `frontend/cms.config.schema.json` in sync with the records.

## Pages (CMS)
Staff (= site owners) manage pages; anyone reads published ones. The block tree is one `jsonb` column.
```
PagesController        /api/pages            [Authorize(StaffOnly)], rate limit "pages"
  GET    /                     → PageSummary[] (incl. blockCount, newest updated first)
  GET    /{id}                 → PageDetail | 404
  POST   /                     CreatePageRequest(title, slug?, blocks?, kind?, externalUrl?) → 201 PageDetail | 400 | 409 slug taken
  POST   /import               ImportPageRequest(title, slug?, blocks, metaTitle?, metaDescription?, tags?) → 201
                                 ImportPageResult(page, missingMediaIds) | 400 — always a new draft, never overwrites
  PUT    /{id}                 UpdatePageRequest(title?, slug?, blocks?, metaTitle?, metaDescription?, status?, tags?) —
                                 partial, all validated before any change, one SaveChanges → PageSummary (slim: no
                                 blocks echo) | 400 (incl. locked slug, non-editable blocks) | 404 | 409. Content →
                                 working copy only; status published = copy it to the live snapshot (also when already
                                 published) + PublishedAt, draft = unpublish (snapshot kept, PublishedAt null); tags = full
                                 replace (tags only: UpdatedAt untouched, no render unless a published post's)
  POST   /{id}/duplicate       → 201 PageDetail: draft "{title} (copy)", slug PageSlugs.UniqueAsync(source slug), blocks/meta/tags
  DELETE /{id}                 → 204 | 400 (locked config page) | 404
  POST/PUT carry [RequestSizeLimit(2 MB)] (global cap is 64 KB)
PublicPagesController  /api/public/pages     [AllowAnonymous], rate limit "pages"
  GET    /{slug}?lang=         → PublicPage (published only, the live snapshot) | 404
PublicStateController  /api/public/state     [AllowAnonymous], rate limit "pages"
  GET    / | /{slug} (?lang=)  → PublicStateResponse(page? (published, null when unknown/draft/no slug), menu? (main),
                                 config, posts) — menu + config + posts from PublicCache; the public shell, data-refresh, dev SSR
PublicPostsController  /api/public/posts     [AllowAnonymous], rate limit "pages"
  GET    /?lang=&tag=&limit=   → PublicPostSummary[] (published posts, newest first; tag repeatable = any of; limit
                                 1-100 else 400) — from PublicCache; the editor's posts block
TagsController         /api/tags             [Authorize(StaffOnly)], rate limit "pages"
  GET    /                     → TagUsage[] (name, pageCount; most used first)
```
- Tags: `Models/Pages/Tag.cs` (`tags`: one `Name` column, always stored normalized by `Tag.Normalize` = trim +
  lowercase; single words, whitespace inside → 400; unique) + `PageTag` junction (`page_tags`, cascade both ways). `TagLimits`: ≤32 chars,
  ≤20 per page. `PageService.UpdateAsync` (tags sent) diffs against the page's `page_tags`, creates missing tags and,
  when one was removed, deletes tags left without pages in one `DELETE` (also after deleting a tagged page), so
  `/api/tags` only lists tags in use. `PageSummary`/`PageDetail.Tags` sorted by name.
- **Draft vs live** (why: `claude-context/ARCHITECTURE.md` → Draft vs live): `Title`/`MetaTitle`/`MetaDescription`/`Blocks` =
  working copy; `PublishedTitle`/`PublishedMetaTitle`/`PublishedMetaDescription`/`PublishedBlocks` = live snapshot (null
  title/blocks = never published; slug + tags are live). Public readers go through `PublicPageService.Live` (projection, never
  loads the working tree), menus/footer/render worker use `PublishedTitle`; `GetAsync` (editor) projects without
  `PublishedBlocks`. Translations: `Translations`/`PublishedTranslations` (jsonb `{code: PageTextTranslation(title,
  metaTitle, metaDescription)}`, empty = untranslated, normalized by `PageTexts.NormalizeTranslations`: code `^[a-z]{2,3}$`,
  trimmed, field limits, empty entries dropped) + per-block `Block.Translations` (see Block validation); public reads go
  through `PublicPageService.Localize(live, code, defaultCode)` (overlay + fallback, strips `translations`) and
  `LiveTitle` (menus, footer links); `GetPublishedByIdsAsync(ids, codes)` returns every language from one query.
  `HasUnpublishedChanges` (stored) = published && working ≠ snapshot (`PageSnapshot.Matches`: block JSON + translations),
  recomputed when content or status is written. Tests that publish via the DB must set `PublishedTitle`/`PublishedBlocks`.
- Page fields (ARCHITECTURE.md → Page fields): `CmsConfig.PageFields` (`PageFieldDef`: key/label/type/hint/options;
  `Services/Cms/PageFields.cs` with `PageFieldValues` Normalize/Fit/MediaIds/Same), `Page.Fields` + `PublishedFields`
  jsonb, `PageDetail`/`PublicPage.Fields`, `UpdatePageRequest`/`ImportPageRequest.Fields`, `CmsPageConfig.Fields` seeded;
  image values in the media refs (`PageFieldValues.MediaIds`); `InstanceConfig.PageFields`.
- Posts (ARCHITECTURE.md → Posts): `Page.Kind` (`PageKind` Page|Post, string, set on create/import/duplicate only),
  `HeroMediaId`/`PublishedHeroMediaId` (snapshot like the title; `PageSnapshot.Matches` compares it; media refs include it;
  pages reject a hero). `PublicPageService.GetPublishedPostsAsync(codes)` → `PublicPostSummary` per language (two queries:
  live posts with string_agg tags but no blocks, heroes); its texts = `Page.PublishedExcerpts` (`PostExcerpts`: first paragraph
  per language, written on publish, cut to 200 characters when read (`MaxLength` = the meta description's); `FillMissingAsync` in `DatabaseSetup` for posts published before v0.8.1); `PageUpdate.PostsChanged` → `PagesController` calls `Refresh()`.
  External posts: `ExternalUrl`/`PublishedExternalUrl` (`ExternalLinks.Normalize`: complete http(s) only; set on create for good, no blocks; generated slugs start with
  `external-`; editing a published one keeps `PublishedAt`). Whatever
  needs `/{slug}` to exist filters with `WithPublicPage()`, never `Status == Published` alone.
- Rich text (`Models/Pages/RichText.cs`, `Services/Pages/RichText.cs`; why: ARCHITECTURE.md → Rich text): a typed Tiptap document as a
  block attribute or translation value (and `NewsletterEmail.Body`). Unknown nodes/marks/attributes fail to deserialize (400);
  `RichText.Normalize` checks structure, heading level 2-4, links and limits, and drops defaults (empty = null / `""`).
  `FirstParagraph` reads documents and old plain strings. **Never compare with `==`** (lists by reference) or as JSON
  text (jsonb reorders keys): `JsonElement.DeepEquals`, as `PageSnapshot.Matches` does.
- `Models/Pages/Page.cs` (entity, `PageStatus` Draft|Published stored as string, `BlockCount` = `PageBlocks.Count`
  of `Blocks`, set on every blocks write + by the seeder, so `GET /api/pages` never reads `Blocks`), `Models/Pages/Block.cs`
  (recursive: `Id`, `Name`, `Dictionary<string, JsonElement> Attributes`, `Translations?` (code → attributes, omitted
  when null), `List<Block> InnerBlocks`).
- `Services/Pages/`: `PageService` (admin CRUD; an update = `ValidateAsync` → `Changes.ApplyTo` → `PageSnapshot.Publish` →
  save → `PageUpdate`) on top of static rules without state: `PageSlugs` (validate, slugify, free slug; `IsKebabCase` also
  for menu handles + config names), `PageBlocks` (validate, count, clone, compare trees), `PageTexts` (title/meta limits,
  translations), `PageTagging` (tags), `PageSnapshot` (working ↔ live copy). `PublicPageService` = what visitors read.
- Services return `ServiceResult<T>` (`Services/ServiceResult.cs`): `ServiceResult.Ok(value)`, `.NotFound`, `.Conflict(…)` (e.g. slug
  taken), `.Invalid(…)`; `result.Failure` passes one on as another result. Controllers map errors to ProblemDetails
  via `this.ToProblem(result, Titles)` (`Controllers/ServiceProblems.cs`: 404 title only, 409/400 with the detail).
  A write that looks something up first (slug, handle, tag) goes through `db.RetryLostRaceAsync` (`Services/WriteConflicts.cs`):
  another request may take or delete it before the save. Status is exposed as lowercase `"draft"|"published"`.
- Slugs: kebab-case, ≤100, generated from title when omitted (dedup `-2`, `-3`; `PageSlugs`), `PageSlugs.Reserved` rejected
  (customer screens incl. `user` for `/user/*`, admin SPA routes, API paths — keep in sync with `PublicScreens` and
  `frontend/src/router/index.ts`; `PublicHtmlController` also uses the list to send non-screen ones to the admin SPA).
  Localized site: the language codes too (`PageSlugs.Validate(slug, cms)`; generated ones get `-page`; `PageSeeder` warns about existing
  pages whose slug became a code).
- Block validation (`PageBlocks.Validate`): id non-empty ≤64, name `^[a-z0-9-]+$`, attribute values primitive or a rich text
  document (normalized in place by `RichText.Normalize(JsonElement, Usage)`; one `Usage` per language = limits per page),
  translations: codes `^[a-z]{2,3}$`, the same values, empty languages dropped (none left → null; unknown codes kept),
  depth ≤10, ≤2000 blocks; null attributes/innerBlocks normalized to empty. No knowledge of block types.
- `AppDbContext` maps `Blocks` (like every jsonb column: `HasJson()` / `HasNullableJson()`, the file-local `JsonColumn`)
  via a System.Text.Json value converter (camelCase) + ValueComparer, column type `jsonb`.
- `Services/DatabaseSetup.cs` = what the app needs in its database, at every start and after a restore: migrate → fill missing
  excerpts → `StaffBootstrapper` → `PageSeeder` → `MenuService.EnsureMainAsync`. A new step goes there.
- `Services/Pages/PageSeeder.cs`: seeds the config's pages, published: **all**
  while the pages table is empty (off with `Bootstrap:SeedPages=false`: the test `ApiFactory` does this,
  `PageSeederTests` turns it on), and **locked/template pages on every start** when their slug is missing.
  `Services/Cms/DefaultPages.cs` = the default config's pages: **Home** (`home`, served at `/`), **Privacy Policy**
  (`privacy-policy`), **Legal** (`legal`), the last two `footer`. Block attributes must match the frontend blocks'
  `attributes` (`blocks/*/index.ts`).
- Render triggers of `PUT` (`PageUpdate(Summary, StatusChanged, LiveChanged, LiveRenamed, PostsChanged)`): status changed →
  `Page(id)` + `Refresh()`; else live changed (publish changes, slug of a published page) → `Page(id)` (+ `Refresh()` when
  the live title in any language or the slug changed); a published post's tags → `Refresh()` (post lists show them); saves of the
  working copy and other tags → nothing.
- Import (`PageService.ImportAsync`, page export files of `frontend/src/lib/pageExport.ts`): same validation as create +
  meta + tags (validated before anything is written); slug = the given one (or the title) through `PageSlugs.UniqueAsync`,
  so taken/reserved/invalid slugs get a free variant instead of 409. Shares `CreateDraftAsync` with `DuplicateAsync`. `missingMediaIds` = `mediaId`s
  (`MediaService.CollectIds`) not in `media_assets`: kept in the blocks, image renders empty.
- Page meta: `MetaTitle` (≤70) / `MetaDescription` (≤200), columns (default ''), edited in the editor (partial PUT; empty
  clears), served in `PageDetail` + `PublicPage`; the public `<head>` builds the title "{meta} | {firm name}" from them.
- Config pages (`CmsConfig`): **locked** (`locked` or `template`) → slug change / delete = 400; `editable: false` → block
  writes = 400 (title, status, tags still allowed). `PageSummary.Locked/Editable` (the admin hides non-editable pages), `PageDetail.Template/Locked/Editable`,
  `PublicPage.Template` (the instance template the public app renders it with).

## Media
Bytes in blob storage (SeaweedFS in the compose stack), metadata + alt text in `media_assets`. Why: `claude-context/ARCHITECTURE.md`.
```
MediaController        /api/media            [Authorize(StaffOnly)], rate limit "pages"
  GET    /                     → MediaItem[] (newest first)
  GET    /{id}                 → MediaItem | 404
  POST   /                     multipart file (+ alt) → 201 MediaItem | 400 (empty/too big/not an image/> 64 megapixels)
  PUT    /{id}                 UpdateMediaRequest(alt, fileName?) → MediaItem | 400 | 404 (fileName = display name only, null keeps it)
  DELETE /{id}                 → 204 | 404 (deletes variants + blob, then row)
  POST carries [RequestSizeLimit] + [RequestFormLimits] = 10 MB + 64 KB
PublicMediaController  /api/public/media     [AllowAnonymous], rate limit "pages"
  GET    /{key}                → file stream (immutable cache, CSP sandbox) | 404 (unknown or malformed key);
                                 key = {id:N}.{ext} (original) or {id:N}-{320|640|960|1280|1920}.webp (variant)
```
- `Services/Media/IBlobStorage.cs` (Put/Get/Delete, `BlobObject`) → `S3BlobStorage` (AWSSDK.S3, path-style,
  SDK v4 checksums set to WHEN_REQUIRED, bucket auto-created on first put). Singleton.
- Renders: alt change (`MediaService.UpdateAsync` → `MediaUpdate(Item, AltChanged)`) and delete → `Refresh()`;
  a display-name rename, the same alt or an upload render nothing.
- **Variants** (resized WebP; why + rules: ARCHITECTURE.md → Resized images): `ImageVariants` (pure SkiaSharp code: `ReadSize`
  (header only), `Create`, `Widths`, `Version`, `MaxPixels`), `MediaVariantService` (`CreateAsync` = resize + store + set the row's
  `Width`/`Height`/`VariantWidths`/`VariantsVersion`; `CreateOrQueueAsync` = the same for uploads, never throws; `DeleteFilesAsync`),
  `MediaVariantQueue` (singleton: `Gate` = one image at a time, `Wake()`), `MediaVariantWorker` (hosted: rows with
  `VariantsVersion < ImageVariants.Version`, at start / on `Wake()`; then `Refresh()`; storage errors retry after 1 min).
  Two key patterns on purpose: `StorageKeyPattern` (originals: backup archives) and `VariantKeyPattern`; public reads and
  the restore's orphan clean-up check both. Changing `Widths` → also `VariantKeyPattern`, `lib/images.ts` and `Version`.
- `ImageMetadata.Strip(bytes, contentType)`: removes EXIF/XMP/IPTC/texts from JPEG, PNG, WebP before storing, keeps orientation + ICC
  profile, never throws (rules: ARCHITECTURE.md → Media). Tests: `TestImages.WithMetadata` builds such files.
- `MediaService`: sniffs magic bytes (JPEG/PNG/GIF/WebP/AVIF, **no SVG**), key `{id:N}.{ext}`, buffers
  uploads (≤10 MB); a failed DB insert deletes the orphaned blob. `ResolveRefsAsync(db, blocks)` collects
  `mediaId` attributes → `MediaRef[]` (with pixel size + variant widths); `PageService` puts it in `PageDetail.Media` /
  `PublicPage.Media`.
- `S3StorageOptions` (`Storage:S3`) is validated with `ValidateOnStart` (not eagerly in Program.cs, so
  WebApplicationFactory config overrides apply). Skipped during OpenAPI generation.

## Menus
```
MenusController        /api/menus            [Authorize(StaffOnly)], rate limit "pages"
  GET    /                     → MenuDetail[] with items (main first, then by handle; the admin switches without a fetch)
  GET    /{id}                 → MenuDetail | 404
  POST   /                     CreateMenuRequest(handle) → 201 | 400 | 409 handle taken
  PUT    /{id}                 UpdateMenuRequest(items) — full replace, 512 KB → MenuDetail | 400 | 404
  DELETE /{id}                 → 204 | 400 (main) | 404
PublicMenusController  /api/public/menus     [AllowAnonymous], rate limit "pages"
  GET    /{handle}?lang=       → PublicMenu (resolved, page titles in that language) | 404
```
- `Models/Menus/Menu.cs`: `menus` (unique kebab `Handle` = the only identifier, no separate name; `Items` jsonb via
  the value-converter pattern). The handle is normalized on create (`MenuService.NormalizeHandle`: "Footer Links" →
  `footer-links`, frontend mirror `normalizeHandle`) and never changes afterwards (site code loads menus by it).
  `MenuItem(Id, Label, PageId?, Url?, Children)`: page link, URL (absolute http(s) or same-site path `/about`,
  `MenuService.IsMenuUrl`; `//host` rejected), or neither = groups its children.
- Renders: updating `main` → `Refresh()`; other menus are client-side only (not in stored HTML), nothing to render.
- `main` (`Menu.MainHandle`) = the public main navigation: seeded on startup by `MenuService.EnsureMainAsync` (after
  the pages, always on; Home + Login, Login only with `publicAuth`), can't be deleted.
- Validation (`MenuLimits`): depth ≤10, ≤200 items, unique item ids, label ≤100 (required unless page link: empty =
  page title), PageId xor Url, Url per `IsMenuUrl`, PageIds must exist.
- Public resolution (`GetPublicAsync`): page links → current slug/title, published only. A link to a draft/deleted page
  becomes a folder when labeled, else its children move up; folders without children are dropped.
- Errors: `ServiceResult<T>` (`Conflict` = handle taken).

## Machine translation (`Services/Translation/`)
```
TranslateController    /api/translate        [Authorize(StaffOnly)], rate limit "pages", 512 KB
  POST   /                     TranslateRequest(target code, texts[], format? text|html) → TranslateResponse(texts[], same order) | 404 off
                                 (no key) | 400 target not a configured non-default code, > 500 texts, a text > 20 000
                                 chars, DeepL can't do the language | 502 DeepL failed (detail = TranslationException message)
```
- `ITranslator` (seam) → `DeepLTranslator` (typed HttpClient, 30 s): host by key (`:fx` → api-free.deepl.com),
  `Authorization: DeepL-Auth-Key`, batches of ≤ 50 texts and ≤ 120 KB as escaped JSON (DeepL: 128 KiB body), 3 in parallel, empty texts skipped, source = default code upper-case, target
  `EN-US`/`EN-GB`, `PT-PT`/`PT-BR`, else the code; `de-CH` results get `ß` → `ss` (not inside tags); `html` → `tag_handling: html` (plain texts must not: `&` and `<` would break); 403/429/456/5xx/network →
  `TranslationException` with a user-facing message.
- `TranslationOptions` (`Translation:DeepL:ApiKey`, `Enabled`); `InstanceConfig.MachineTranslation` tells the admin
  (the key never leaves the API).

## Public HTML (pre-rendered pages)
Why + full flow: `claude-context/ARCHITECTURE.md` → Public pages.
```
PublicHtmlController   /api/public/html      [AllowAnonymous], rate limit "pages", not in OpenAPI (nginx-facing)
  GET|HEAD /                   → home page HTML
  GET|HEAD /{slug}             → (one query: page + current rendered row, without the HTML when `If-None-Match` names it) 200 stored HTML (weak ETag, no-cache, 304) | 404 rendered not-found page
                                 | 301 → / (`home`) | X-Accel-Redirect: /index.html (PageSlugs.Reserved → admin SPA)
                                 | X-Accel-Redirect: /public.html (no fresh HTML yet → client-rendered shell)
                                 | customer screen (PublicScreens: login, register, ...) → see below
  GET|HEAD /user/{name}        → customer account page (user/profile, user/password) | 404 not-found page
  GET|HEAD /{lang}/{slug}, /{lang}/user/{name}  (localized site) → the same in that language; `/{code}` alone = its home;
                                 default code → 301 unprefixed; unknown code → 404; reserved non-screen → 301 unprefixed
  unprefixed page/screen/home + `cms_lang` cookie naming another configured code → 302 to its prefixed path (query kept);
  localized: `Vary: Cookie` on every response. Single-language site: no prefixes, no redirect, no Vary
  GET|HEAD /api/public/not-found/{**path}  every address that is neither a page's nor a file (nginx `@not_found`) → 404 not-found
                                 page in the language of the path's prefix
  screens: public auth off or unknown → 404 not-found page; RenderStatus.Screens of the current renderer version →
           200 (no-cache, data-refresh marker after a quiet change); else → /public.html shell
SitemapController      /api/public           same access, rate limit, not in OpenAPI either
  GET|HEAD /robots.txt, /sitemap.xml (nginx serves them at the site root): published pages + posts, lastmod = PublishedAt,
                                 localized: one entry per language with hreflang alternates
```
- `Services/Rendering/`: `RenderQueue` (`IRenderQueue`, called by controllers after a successful write: `Page(id)` =
  that page's content (stale → shell until re-rendered), `Refresh()` = main menu, site config, media alt/delete, page
  live title/slug change (`PageService.UpdateAsync` → `PageUpdate.LiveRenamed`), publish/unpublish (+ `Page(id)`)/delete
  (all pages, stored HTML stays servable, marked right away; the worker's widening is only a safety net), `All()` = backup restore only (everything stale); `Requeue(id?)` = worker-internal, no invalidation),
  `RenderStatus` (singleton: renderer `CurrentVersion`, in-memory `NotFoundHtml` (per language code) + `Screens` (`RenderedScreens`: HTML
  by `RenderedScreens.Key(code, path)` = `de:user/profile`, render start, version; rendered with every full render, only with public auth), change timestamps → `IsFresh`,
  refresh marker → `NeedsRefresh`: `PublicHtmlController` adds `data-refresh` to `#__STATE__` and an `-r` ETag suffix,
  the public client then refetches the main menu + site config),
  `PublicCache` (singleton: resolved public menus by (code, handle) + `SiteConfigResponse` per code, generation-checked; a miss loads all
  languages at once via `MenuService.GetPublicAsync(handle, codes)` / `SiteConfigService.GetAsync(codes)`; invalidated by
  `RenderQueue.Refresh()/All()` and every `MenusController` write; readers: public menu/site-config endpoints, the
  worker, `PublicStateController`; tests writing the DB directly must `Invalidate()`),
  `HttpRendererClient` (`IRendererClient`, typed HttpClient to the Node renderer; `RenderState` mirrors
  `frontend/src/public/state.ts`), `PublicScreens` (screen paths; mirrors
  `frontend/src/public/screens/index.ts`), `RenderWorker` (hosted: debounced render loop + version check every
  `CheckIntervalSeconds` (stale = a published page lacks a current row in some configured language, not counting
  known render failures); failures retry after 30 s, except a renderer 500 for one page and language (a block view
  throwing on its data): logged, skipped (the others still render, it's served as the shell) and recorded in
  `RenderStatus` (`MarkFailed`/`HasFailed`, per renderer version) until the page changes or the version does; widen check = one query over the queued ids (default language's rows); every page/screen/not-found rendered
  once per language (`RenderState.Lang`); full render deletes rows of unpublished pages + unconfigured languages; chunks of 20 pages:
  `PublicPageService.GetPublishedByIdsAsync`, existing row ids (old HTML never read: `Update` of a fresh entity), committed per
  chunk, row by row after an FK violation; logs the duration).
- `Models/Rendering/RenderedPage.cs` → `rendered_pages` (PK `(PageId, Lang)`, FK `PageId` cascade; `Lang` = code): `Html`, the `Title`/`Slug` it was
  rendered with (a difference widens a one-page job to all), `RendererVersion`, `RenderedAt` (= render start, compared
  with change timestamps). Only rows of the current renderer version and newer than the last change are served.
- `Renderer:BaseUrl` empty → worker off, every page is the shell (integration tests, `dotnet run` without the renderer).

## Backups (`Services/Backup/`)
Design, archive layout and the restore sequence: `claude-context/ARCHITECTURE.md` → Backups.
```
BackupsController           /api/backups             [Authorize(SuperAdmin)], rate limit "auth" (general)
  GET    /settings             → BackupSettingsResponse (schedule + nextRunAt, directory, hostPath, freeBytes, maxUploadBytes)
  PUT    /settings             UpdateBackupSettingsRequest(interval off|daily|weekly|biweekly|monthly, timeOfDay "HH:mm" UTC,
                                 weekday 0-6, dayOfMonth 1-28, retention 1-100)
  GET    /                     → BackupInfo[] (name, kind from the file name, createdAt/cmsVersion/mediaCount from the manifest, error)
  POST   /                     → 201 BackupInfo (manual) | 409 busy | 500 tool/disk failure (detail = message)
  GET    /{name}               → application/gzip file (range) | 404
  DELETE /{name}               → 204 | 404 | 409
  POST   /upload               multipart `file` (no Kestrel cap; ≤ Backup:MaxUploadMegabytes) → 201 BackupInfo (upload-…) | 400 damaged/not a backup
  POST   /{name}/restore       → RestoreResult(preRestoreBackup) | 400 damaged/newer schema | 404 | 409 | 500
```
- `BackupService` (scoped): Create/List/Delete/SaveUpload/Restore/RunScheduledAsync, `ServiceResult<T>` (`Conflict`
  = busy), tool/disk failures throw `BackupFailedException` (controller → 500 with the message).
  Names only via `BackupArchive.NamePattern()` (no traversal); work files in `<dir>/.work/<guid>`, archives written as `.partial`
  (`DeleteLeftovers` removes both after a crash).
- `BackupArchive` (layout, manifest record, `ReadManifestAsync` = first entry only, `ScanAsync` = full read + checks),
  `BackupSchedule` (pure due/next logic, unit-tested), `BackupScheduler` (hosted, at start `DeleteLeftovers`, 1-min tick: `DeleteExpired` (> 2 years,
  any kind, by the file-name timestamp `BackupArchive.StoredAt`) + `RunScheduledAsync`; tests remove it),
  `BackupLock` (singleton: `TryEnter`, `Maintenance()` → the Program.cs middleware answers other `/api` requests 503).
- `IDatabaseDumper` → `PgDumper`: `pg_dump --snapshot`, `pg_restore -f - | psql -1` (credentials via `PG*` env from
  `ConnectionStrings:Postgres`; ends psql's input only after pg_restore exited 0, else kills it = rollback).
- `Models/Backup/BackupSettings.cs` → `backup_settings` singleton (no FKs: survives restores), `BackupTables.DataExcluded`.
- Restore resets every media row's variants (`VariantsVersion` 0) and wakes `MediaVariantWorker`: archives hold originals only.
- `IBlobStorage.ListKeysAsync` (restore removes unreferenced blobs + variants of unreferenced ids), `MediaService.ContentTypeOf(key)` (re-upload).

## User management (`Services/Auth/UserAdminService.cs`, admin: Profile → Users; why: ARCHITECTURE.md → Auth model)
```
StaffUsersController        /api/staff               [Authorize(SuperAdmin)], rate limit "auth" (general)
  GET    /                     → StaffUser[] (by email)
  PUT    /{id}                 UpdateStaffUserRequest (partial; displayName "" clears) → StaffUser | 400 own block/role | 404 | 409 email
  POST   /{id}/password        SetStaffPasswordRequest(min12) → StaffUser (temporary: MustChangePassword) | 400 own | 404
  DELETE /{id}/2fa             → StaffUser (set up again at the next login) | 400 own | 404
  DELETE /{id}                 → 204 (their pages/media/menus stay) | 400 own | 404          create: POST /api/auth/staff/register
CustomersController         /api/customers           [Authorize(StaffOnly)] [PublicAuthGate], rate limit "auth" (general)
  GET    /?search=&page=&pageSize=  → CustomerUserPage (items newest first, total; search = part of email/name, pageSize ≤100)
  PUT    /{id}                 UpdateCustomerUserRequest(isActive) → CustomerUser | 404
  DELETE /{id}                 [Authorize(SuperAdmin)] → 204 | 404
```
`[RequireFreshCode]` (403 `two_factor_required`): password, 2fa, register; PUT only when the role changes.
Role change = swap `super_admin` / `staff`, other roles stay. Block, role change and password reset revoke all refresh tokens.

## Site config
One row (`site_config`, `Id = 1`, created on first PUT). Shaped by the instance config: `CmsConfig.SiteConfigSchema()` =
core field `firmName` + core group `contact` (presets address/phone/email, all default, custom entries allowed; an
instance definition with the same key replaces them) + the instance's `siteConfig.fields` / `siteConfig.groups`.
```
SiteConfigController        /api/site-config         [Authorize(StaffOnly)], rate limit "pages"
  GET    /                     → SiteConfigResponse
  PUT    /                     UpdateSiteConfigRequest(fields{}, groups{}, logoMediaId?, iconMediaId?) — full replace → SiteConfigResponse | 400
PublicSiteConfigController  /api/public/site-config  [AllowAnonymous], rate limit "pages"
  GET    /?lang=               → SiteConfigResponse (footer, templates, favicon of the public site; footer link titles in that language)
```
- Stored: `Values` jsonb `SiteConfigValues { Fields: {key: string}, Groups: {key: ConfigEntryValue[]} }` (value
  converter like `Page.Blocks`), `LogoMediaId`/`IconMediaId`/`ShareImageMediaId` (og:image fallback) → `media_assets`
  ON DELETE SET NULL, `UpdatedAt`/`UpdatedById`.
- Entry `ConfigEntryValue(Id, Key, Type, Value, Address?, Title?)`: key = a preset key (type comes from the preset) or the
  owner's own name (custom). `Title` = the owner's own title of a preset entry (null = the preset's label). Type `text|email|phone|link|address`; `address` (street, postal code, city, country) in
  `Address`, `Value` empty; fixed fields can't be address.
- Read (`SiteConfigService.Resolve`): fitted to the current schema: every field (empty if missing), every group (stored
  entries, or the default entries if never saved; ids = preset keys), required entries always present, unknown keys
  and disallowed custom entries dropped, preset types applied, `Label` = title, else preset label, else key →
  `ConfigEntry(Id, Key, Label, ..., Title?)`.
- Write (`Normalize`): known field/group keys only, required fields non-empty; per group ≤50 entries, key 1-50
  unique case-insensitively, custom only if `allowCustom`, required presets present, missing ids generated, link =
  absolute http(s) (typed without a scheme → `https://` added), email = plain address, value ≤1000, address parts ≤200,
  title ≤50 (blank or the preset's label → null). Strings trimmed. Errors → 400
  `Invalid configuration.` with a detail naming the field/entry.
- `SiteConfigResponse.FooterLinks` (not stored): published pages marked `footer` in the instance config, in config order.

## Auth overview
Two independent user types, separate tables and controllers. Shared flows (login, refresh, logout,
password, profile) live in `PrincipalAuthService<TUser>`; both entities implement `IAuthPrincipal`.

| | Customer | Staff |
|---|---|---|
| table | `customers` | `staff` |
| controller | `CustomerAuthController` | `StaffAuthController` |
| route prefix | `/api/auth/customer` | `/api/auth/staff` |
| register | self-service (signs in) | SuperAdmin only (returns `UserInfo`, no session; the password is temporary) |
| roles | none | many-to-many `staff_roles` |
| multi-tenancy | no | `OrganizationId` (nullable) |

## Endpoints (both controllers have same shape)
```
POST /register           (staff: requires [Authorize(Policy="SuperAdmin")])
POST /login
POST /refresh            (reads the refresh_token cookie; rotates it)
POST /logout             (revokes the cookie's token and clears the cookie)
GET  /me                 (customer: CustomerOnly | staff: StaffSession)
POST /change-password    (customer: CustomerOnly | staff: StaffSession, new = current → 400) — verifies current password, updates hash, revokes all refresh tokens
Staff only (why: ARCHITECTURE.md → Two-factor login):
POST /login              → StaffLoginResponse(session? | challenge?)   POST /login/verify  VerifyLoginRequest(challenge, code) → AuthResponse | 400 wrong/locked | 401 start over
GET  /2fa                StaffOnly → TwoFactorStatus     POST /2fa/verify  StaffOnly, code → AuthResponse with a fresh code
POST /2fa/setup          StaffSession + live cookie → secret + otpauth URI   POST /2fa/confirm  code → new session + recovery codes
POST /2fa/recovery-codes StaffOnly + fresh code → 10 new codes
POST /profile            (customer: CustomerOnly | staff: StaffOnly) — updates display name
```

### Email flows (customer only, anonymous; on `CustomerAuthController`)
```
POST /request-verification   issues an EmailVerification token, emails the link — always 204 (no enumeration)
POST /confirm-email          consumes the token, sets IsEmailConfirmed=true — 204 / 400 invalid|expired
POST /forgot-password        issues a PasswordReset token, emails the link — always 204 (no enumeration)
POST /reset-password         consumes the token, sets new password hash, revokes all refresh tokens — 204 / 400
```
Staff has no `IsEmailConfirmed` and is admin-provisioned, so these are customer-only. Login is **not**
gated on confirmation — confirming only flips the flag.

## JWT
- Access token: 15 min, signed HS256, claims: `sub` `email` `jti` `user_type` `role` `org_id`, `pwd_change`
  (only while `Staff.MustChangePassword`)
  `2fa_setup` (no 2FA yet), `2fa_at` (last code of the session, `FreshCode`)
- Refresh token: `SecureToken` (64 random bytes → base64url, SHA-256 hash stored), 30-day expiry.
  Sent only as an HttpOnly, SameSite=Strict `refresh_token` cookie scoped to `/api/auth/{customer|staff}`
  (Secure unless Development; `Auth:SecureCookie` overrides). Never in response bodies.
- Rotation is atomic (conditional `ExecuteUpdate`); reusing a rotated token more than 30 s later
  revokes all of the user's sessions (`RefreshTokenService`). Rotation + new token are one transaction that locks the
  user's row, so ending the sessions (`SaveAndRevokeAllAsync`: password reset; `ChangePasswordAsync`: lock, reload, then
  `RevokeAllAsync`) also catches a refresh under way.
- Signing key: `Jwt:SigningKey` config (≥32 chars outside Development; known placeholder keys rejected)
- Login for unknown emails runs a dummy PBKDF2 verify (no timing enumeration); outdated hashes are
  rehashed on login.
- First super admin: `Bootstrap:SuperAdminEmail` / `Bootstrap:SuperAdminPassword` (`StaffBootstrapper`); fresh-install page seed: `Bootstrap:SeedPages`

## Authorization policies (Program.cs)
```
CustomerOnly  → user_type == "customer"
StaffSession  → user_type == "staff" (also with a temporary password or without 2FA: only /me, /change-password, /2fa/setup, /2fa/confirm)
StaffOnly     → user_type == "staff" AND no pwd_change / 2fa_setup claim AND the account in the
                database is active with 2FA on (ActiveStaffRequirement: one query; blocked / deleted / reset → 403 at once;
                token older than Staff.SessionsEndedAt → 401, SessionEndedResultHandler)
SuperAdmin    → StaffOnly AND role == "super_admin", role checked in the same query
```

## Services (Program.cs DI)
```
PasswordHashService   Singleton   PBKDF2 via ASP.NET Core Identity PasswordHasher
JwtTokenService       Singleton   access tokens (JsonWebTokenHandler), refresh-token generation
RefreshTokenService   Scoped      refresh-token issue / rotate / revoke / revoke-all
CustomerAuthService   Scoped      customer register + shared flows (PrincipalAuthService)
StaffAuthService      Scoped      staff register + shared flows (PrincipalAuthService)
TwoFactorCrypto       Singleton   2FA secrets encrypted, recovery codes hashed (TwoFactor:Key)
TwoFactorService      Scoped      2FA set-up, codes, recovery codes, reset
UserAdminService      Scoped      user management: staff (super admins) + customer logins
ActiveStaffHandler    Scoped      authorization handler of ActiveStaffRequirement
AccountService        Scoped      customer email-verification + password-reset flows
CmsConfig             Singleton   instance config (CmsConfigLoader.Load), see Instance config
PageService           Scoped      CMS pages: CRUD (one partial update incl. status + tags), duplicate, publish, config page rules
PublicPageService     Scoped      what visitors read: live snapshots by slug / ids / as post list, Localize, LiveTitle
MediaService          Scoped      media library: upload validation, alt, delete, resolve block media refs
MediaVariantService   Scoped      resized WebP versions: create + store, delete
MediaVariantQueue     Singleton   one image at a time, wakes the worker
MediaVariantWorker    Hosted      makes missing variants (upgrade, restore, failed uploads)
SiteConfigService       Scoped      site config: get / replace, field + media validation
RenderQueue/IRenderQueue, RenderStatus  Singleton  public-page render jobs + freshness state
PublicCache           Singleton   public menus + site config (invalidated by Refresh()/All() + menu writes)
IRendererClient       Typed HttpClient  HttpRendererClient → Node renderer (Renderer:BaseUrl)
ITranslator           Typed HttpClient  DeepLTranslator (Translation:DeepL:ApiKey; TranslateController 404s without it)
RenderWorker          Hosted      renders published pages to rendered_pages
MenuService           Scoped      menus: CRUD, item validation, public resolution, main-menu seed
IBlobStorage          Singleton   S3BlobStorage (tests: InMemoryBlobStorage)
EmailQueue/IEmailQueue Singleton  in-memory queue; EmailDispatcher (hosted) sends via IEmailSender
TokenCleanupService   Hosted      every 6 h deletes tokens expired/revoked > 7 days ago
BackupService         Scoped      full backups: create / list / upload / delete / restore / scheduled run
BackupLock            Singleton   one backup operation at a time + restore maintenance gate
IDatabaseDumper       Singleton   PgDumper (pg_dump / pg_restore / psql)
BackupScheduler       Hosted      every minute: automatic backup when due
IEmailSender          Singleton   ConsoleEmailSender (default, logs the link) when Email:Host empty; MailKitEmailSender (SMTP) otherwise
```

## Email (Services/Email/)
`IEmailSender` is the provider-agnostic seam (`EmailMessage` = To/Subject/Body, optional `Html` + `Headers`; `Delivers` = false for the
console sender; `OpenAsync()` = several mails over one connection; a refused recipient throws `EmailRejectedException`, everything else
is the server's failure). With a login only over TLS (`MailKitEmailSender.SocketOptions`). The
sender is chosen in `Program.cs` by config: `ConsoleEmailSender` when `Email:Host` is empty (dev/test:
the link is written to the API logs), else `MailKitEmailSender` (MailKit SMTP). `EmailOptions` binds
the `Email` section. Account emails are queued (`IEmailQueue`) and sent by `EmailDispatcher`, so
request latency doesn't depend on SMTP (or reveal whether an account exists).

`VerificationToken` (`Models/Auth/VerificationToken.cs`, table `verification_tokens`) is a hashed,
single-purpose token mirroring `RefreshToken`: SHA-256 hash at rest, `Purpose` enum
(`EmailVerification` | `PasswordReset`), `ExpiresAt`/`ConsumedAt`, owner `CustomerId XOR StaffId`
check constraint (`ck_verification_token_single_owner`). The raw token only ever lives in the emailed
link. `AccountService` issues/consumes them; issuing one consumes older unused tokens of the same
purpose. A successful reset also marks the email confirmed.

## Key files
```
Program.cs                          # DI registration, middleware, CORS, JWT config, auto-migrate
AppDbContext.cs                     # DbContext: Customers, Staff, Roles, StaffRoles, RefreshTokens, VerificationTokens, Pages, MediaAssets, SiteConfig, Tags, PageTags, Menus, RenderedPages
Models/Pages/Page.cs, Block.cs      # CMS page entity + block tree node
Models/Dto/Pages.cs                 # page DTOs
Services/Pages/PageService.cs       # page logic (writes, admin reads)
Services/Pages/PublicPageService.cs # live snapshots for visitors
Services/WriteConflicts.cs          # RetryLostRaceAsync, IsUniqueViolation
Controllers/PagesController.cs      # staff page API
Controllers/PublicPagesController.cs  # anonymous published-page reads
Models/Media/MediaAsset.cs          # media entity (StorageKey, FileName, ContentType, Size, Alt, Width/Height, VariantWidths, VariantsVersion)
Models/Dto/Media.cs                 # MediaItem, MediaRef, UpdateMediaRequest
Services/Media/                     # IBlobStorage, S3BlobStorage (+ S3StorageOptions), MediaService, ImageMetadata, ImageVariants, MediaVariantService (+ Queue), MediaVariantWorker
Controllers/MediaController.cs, PublicMediaController.cs
Models/Site/SiteConfig.cs           # site config entity + SiteConfigValues, ConfigEntryValue, ConfigAddress, ConfigFieldType, ConfigLimits
Models/Dto/SiteConfig.cs            # SiteConfigResponse, UpdateSiteConfigRequest
Services/Site/SiteConfigService.cs, Controllers/SiteConfigController.cs, PublicSiteConfigController.cs
Models/Auth/Customer.cs             # entity
Models/Auth/Staff.cs                # entity (has OrganizationId, MustChangePassword, StaffRoles nav)
Models/Auth/Role.cs                 # entity (seeded: "super_admin", "staff")
Models/Auth/JWT/RefreshToken.cs     # entity (TokenHash, UserType, IsActive computed, RevokedAt)
Models/Dto/Auth.cs                  # auth request/response DTOs
Services/Auth/CustomerAuthService.cs
Services/Auth/StaffAuthService.cs
Services/Auth/JWT/JwtTokenService.cs
Services/Auth/JWT/PasswordHashService.cs
Migrations/                         # EF migrations, auto-applied on startup
appsettings.json                    # base config
appsettings.Development.json        # dev overrides
```

## Newsletter (`Services/Newsletter/`; why: ARCHITECTURE.md → Newsletter)
```
NewsletterSql       set-based writes; the only place that works out DueAt (rescheduling writes only rows that differ). No `{}` in its raw SQL (EF placeholders)
NewsletterMailer    one batch: due subscribers (confirm emails first) → render once per mail + language (`Mail`: Confirm | Post | Series;
                    renderer 500 = its readers wait an hour, the others go on) → send → save; RescheduleAsync
NewsletterWorker    hosted: sleeps until the next DueAt or a NewsletterSignal (Wake / Changed); off without SMTP or renderer
NewsletterCache     emails + settings in memory, outdated by NewsletterSignal.Changed
NewsletterService   what the controllers call; NewsletterOptions = pace (section Newsletter)

PublicNewsletterController  /api/public/newsletter   [NewsletterGate], rate limit "newsletter"
  POST /subscribe {email, lang?, website? (bot trap)} → {confirmationNeeded}, the same for known addresses
  POST /confirm {token}, POST /unsubscribe?token=     → {found}; GET /unsubscribe → redirect to the page
NewsletterController        /api/newsletter           [StaffOnly] [NewsletterGate]
  GET / → overview | POST emails, PUT|DELETE emails/{id}, PUT emails/order {ids}, POST emails/{id}/test (to oneself)
  PUT settings | GET subscribers?search=&page= (50 per page), GET subscribers/export (CSV, all), DELETE subscribers/{id}
```
Tables `newsletter_emails`, `newsletter_subscribers` (unique `Email`, `Token`; index `DueAt`), `newsletter_settings` (one row).
`PageService` queues a post at its first publish; `PagesController` and `BackupService` call `NewsletterSignal.Changed`.

## Config keys (appsettings.json)
In docker these are overridden by env vars from `.env` (mapped via `Section__Key` in
compose); host-side `dotnet run` uses the appsettings values below.
```
ConnectionStrings:Postgres          # the app's own role, from DB_NAME + DB_APP_* in compose.yaml
ConnectionStrings:PostgresAdmin     # superuser; only `--setup-database-role` (the db-init container, Services/DatabaseRole.cs) reads it
Jwt:Issuer                          # "website-template"          ← API_JWT_ISSUER
Jwt:Audience                        # "website-template-clients"  ← API_JWT_AUDIENCE
Jwt:SigningKey                      # from API_JWT_KEY env var
Jwt:AccessTokenMinutes              # 15                          ← API_JWT_ACCESS_MINUTES
Jwt:RefreshTokenDays                # 30                          ← API_JWT_REFRESH_DAYS
TwoFactor:Key                       # required outside Development ← TWO_FACTOR_KEY
Cors:Origins                        # comma-separated string      ← CORS_ORIGINS
RateLimiting:PermitLimit/WindowSeconds/QueueLimit                ← RATE_LIMIT_* (credential endpoints)
RateLimiting:General:PermitLimit/WindowSeconds                   ← RATE_LIMIT_GENERAL_*
Newsletter:BatchSize/BatchIntervalSeconds/PostDelayMinutes       # 40 / 60 / 5
RateLimiting:Newsletter:PermitLimit/WindowSeconds                # signups, default 5/600 s
RateLimiting:Pages:PermitLimit/WindowSeconds                     ← RATE_LIMIT_PAGES_* (default 600/60 s)
ForwardedHeaders:KnownNetworks      # CIDRs trusted for X-Forwarded-For ← FORWARDED_KNOWN_NETWORKS
Auth:SecureCookie                   # refresh cookie Secure flag  ← AUTH_SECURE_COOKIE
Bootstrap:SuperAdminEmail/Password  # first super admin           ← BOOTSTRAP_SUPERADMIN_*
Email:Host/Port/User/Password                       # SMTP; empty Host → console sender  ← SMTP_*
Email:From                          # envelope from address       ← EMAIL_FROM
Email:FromName                      # display name                ← EMAIL_FROM_NAME
Email:LinkBaseUrl                   # frontend origin for email links (no trailing slash) ← APP_BASE_URL
Email:VerificationLinkExpiryHours   # 24
Email:ResetLinkExpiryHours          # 1
Storage:S3:ServiceUrl               # http://seaweedfs:8333 in compose.yaml (required, validated on start)
Storage:S3:AccessKey/SecretKey      # ← S3_ACCESS_KEY / S3_SECRET_KEY (required)
Storage:S3:Bucket                   # "media"                     ← S3_BUCKET
Storage:S3:Region                   # "us-east-1" (signing only)
Renderer:BaseUrl                    # http://renderer:8080 in compose.yaml; empty → no pre-rendering
Renderer:PublicBaseUrl              # site origin for canonical/OG URLs ← APP_BASE_URL
Renderer:DebounceMilliseconds       # 1000
Renderer:CheckIntervalSeconds       # 60
Backup:Directory                    # "/backups" (Development: "backups", relative to the content root)
Backup:HostPath                     # display only: host side of the mount  ← BACKUP_DIR
Backup:MaxUploadMegabytes           # 2048 (nginx /api/backups allows 2g)
Translation:DeepL:ApiKey            # editor machine translation; empty = off ← DEEPL_API_KEY
Cms:Version                         # "dev"; release images: the tag (Dockerfile ARG CMS_VERSION), in backup manifests
Cms:ConfigPath                      # instance config file, relative to the content root (default cms.config.json)
```

## DTOs (Models/Dto/Auth.cs, Models/Dto/Pages.cs) — never expose entities directly
```
All strings have MaxLength (email 256, password/name 128, token 512).
RegisterRequest         Email, Password(min8), DisplayName
StaffRegisterRequest    : RegisterRequest (Password min12) + OrganizationId, Roles[]
LoginRequest            Email, Password
AuthResponse            AccessToken, AccessTokenExpiresAt, UserInfo   (refresh token → cookie)
UserInfo                Id, Email, DisplayName, UserType, Roles[], OrganizationId, MustChangePassword
StaffUser / CustomerUser (Models/Dto/Users.cs)  what the Users tab lists
ChangePasswordRequest   CurrentPassword, NewPassword(min8); staff: StaffChangePasswordRequest (min12)
UpdateProfileRequest    DisplayName
RequestVerificationRequest  Email
ConfirmEmailRequest         Token
ForgotPasswordRequest       Email
ResetPasswordRequest        Token, NewPassword(min8)
PageSummary / PageDetail    Id, Title, Slug, Status, Tags, BlockCount | Blocks + Media (working copy), CreatedAt, UpdatedAt,
                            PublishedAt, HasUnpublishedChanges, Locked, Editable (both from the instance config) | Template? (detail), MetaTitle, MetaDescription, Translations
CreatePageRequest           Title(≤200), Slug?(≤100), Blocks?
ImportPageRequest           Title, Slug?, Blocks, MetaTitle?, MetaDescription?, Tags?, Translations?   ImportPageResult  Page, MissingMediaIds
UpdatePageRequest           Title?, Slug?, Blocks?, MetaTitle?(≤70), MetaDescription?(≤200), Status?, Tags?(≤20), Translations? (full replace)   (partial)
PageTextTranslation         Title, MetaTitle, MetaDescription   ("" = untranslated)
PublicStateResponse         Page?, Menu?, Config
PublicPage                  Title, Slug, Blocks, Media, PublishedAt, Template?, MetaTitle, MetaDescription (live snapshot, localized, no translations)
InstanceConfig              PublicAuth, ExcludedBlocks, SiteConfig (SiteConfigSchema: fields[], groups[]), MachineTranslation
TranslateRequest            Target (code), Texts[], Format? (text | html)   TranslateResponse  Texts[]
TagUsage                    Name, PageCount
MenuDetail                  Id, Handle, Items, CreatedAt, UpdatedAt
CreateMenuRequest           Handle(≤50)   UpdateMenuRequest  Items
PublicMenu / PublicMenuItem Handle, Items | Label, Slug?, Url?, Children
MediaItem                   Id, Url, FileName, ContentType, Size, Alt(≤100), CreatedAt, Width?, Height?, VariantWidths
MediaRef                    Id, Url, Alt, Width?, Height?, VariantWidths   (page responses)
UpdateMediaRequest          Alt?
BackupSettingsResponse    Interval, TimeOfDay, Weekday, DayOfMonth, Retention, LastRunAt?, LastError?, NextRunAt?, Directory, HostPath?, FreeBytes?, MaxUploadBytes, MaxAgeYears
UpdateBackupSettingsRequest  Interval, TimeOfDay("HH:mm"), Weekday(0-6), DayOfMonth(1-28), Retention(1-100)
BackupInfo                Name, Kind (auto|manual|pre-restore|upload), CreatedAt, Size, CmsVersion?, MediaCount?, Error?   RestoreResult  PreRestoreBackup
SiteConfigResponse        Fields {key: value}, Groups {key: ConfigEntry[]}, Logo?/Icon?/ShareImage? (MediaRef), UpdatedAt?, FooterLinks
ConfigEntry               Id, Key, Label, Type, Value, Address?
UpdateSiteConfigRequest   Fields {key: value}, Groups {key: ConfigEntryValue[]}, LogoMediaId?, IconMediaId?, ShareImageMediaId?   (full replace)
```

## Adding a feature
1. Entity in `Models/` + configure in `AppDbContext.cs`
2. `dotnet ef migrations add <Name>` → commit migration files
3. DTO in `Models/Dto/`
4. Service in `Services/` (failures as `ServiceResult<T>`) → register Scoped in `Program.cs`
5. Controller in `Controllers/` → inject service, apply `[Authorize(Policy="...")]`, errors via `this.ToProblem(result, Titles)`

## DB tables
`customers`, `staff`, `staff_recovery_codes`, `roles` (seeded), `staff_roles` (junction), `refresh_tokens`,
`verification_tokens`, `pages` (unique `Slug`, index on `Status`, `Blocks` jsonb + the `Published*` snapshot,
`CreatedById`/`UpdatedById` → staff ON DELETE SET NULL), `media_assets` (unique `StorageKey`, index on `CreatedAt`,
`CreatedById` → staff ON DELETE SET NULL), `site_config` (singleton, `Values` jsonb, logo/icon/share image →
media_assets SET NULL), `tags` + `page_tags` and `menus` (unique tag `Name`, unique menu `Handle`, `Items` jsonb),
`rendered_pages` (PK `(PageId, Lang)`, FK `PageId` → pages CASCADE), `backup_settings` (singleton, enums as strings, no FKs)

**Migrations were squashed into one `Init` on 2026-10-15** (no database held real data). From now on they are fixed:
add new ones, never edit or squash existing ones. A database created before the squash doesn't match the new history:
wipe it (`docker compose down -v`); backups made before it are refused on restore (unknown migration id).
Constraints: email unique per table; refresh_token + verification_token owner check
(CustomerId XOR StaffId non-null)

## Hardening

### Global exception handler
`GlobalExceptionHandler.cs` implements `IExceptionHandler`. All unhandled exceptions return RFC 7807 `application/problem+json` with `status`, `title`, `traceId`. Exception details are included only in Development. Exception: a NUL character in a string or in jsonb (Postgres refuses it, model validation doesn't) → 400.

### Rate limiting (`RateLimitPolicies`)
Fixed-window limiters partitioned by client IP (real IP via `UseForwardedHeaders`; IPv6 by /64, `ClientPartition`). Returns `429`
with `Retry-After`.
- `auth-credentials` — login, register, email flows, change-password: `RateLimiting:*` (default 10/60 s)
- `auth` — controller default (refresh, logout, me, profile): `RateLimiting:General:*` (default 120/60 s)
- `newsletter` — signup, confirm, unsubscribe: `RateLimiting:Newsletter:*` (default 5/600 s)
- `pages` — page editor + public page reads: `RateLimiting:Pages:*` (default 600/60 s; the editor autosaves)

Staff accounts also lock after wrong passwords / codes (`LoginLockout`, ARCHITECTURE.md → Two-factor login); customers don't.

### Other hardening
Security headers (`nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Cache-Control: no-store`
on everything but `/api/public`), 64 KB request body limit (2 MB on page writes via `[RequestSizeLimit]`), Swagger UI only in Development.

### Health check
`GET /health` returns `200 Healthy` when Postgres is reachable, `503 Unhealthy` otherwise. Uses `AspNetCore.HealthChecks.NpgSql`.

### Swagger Bearer auth
The "Authorize" button in `/swagger` accepts a JWT. Paste an access token to call protected endpoints.

### Middleware order (Program.cs)
`UseForwardedHeaders` → `UseExceptionHandler` → security headers → restore gate (503) → `UseSwagger`/`UseSwaggerUI` (dev) → `UseCors` → `UseAuthentication` → `UseAuthorization` → `UseRateLimiter` → `MapControllers` + `MapHealthChecks`
(No `UseHttpsRedirection`: TLS terminates at the proxy.)

## Testing (`Tests/`)
xUnit v3 + AwesomeAssertions + Testcontainers.PostgreSql (`Tests/Tests.csproj`, net11.0).
```
Unit/Services/        ImageVariants (files from TestImages.cs), JwtTokenService, PasswordHashService, Customer/StaffAuthService, PageService, CmsConfigLoader, BackupSchedule,
                      DeepLTranslator (fake HttpMessageHandler)
                      (EF InMemory via Unit/TestDbContextFactory.cs; ExecuteUpdate-based
                      flows such as refresh rotation are covered by integration tests)
Integration/          ApiFactory.cs (WebApplicationFactory + Testcontainers PostgreSQL),
                      CustomerAuthTests, StaffAuthTests, UserAdminTests, HealthCheckTests,
                      RateLimitingTests, ExceptionHandlerTests, EmailFlowTests,
                      BootstrapTests, TokenCleanupTests, PagesTests, MediaTests, SiteConfigTests, TagsTests, MenusTests (AuthCookies.cs: refresh-cookie helpers),
                      InstanceConfigTests (locked/template pages, footer links, public auth off; own CmsConfig via ConfigureTestServices),
                      RenderingTests (FakeRenderer replaces IRendererClient; fast debounce/check config;
                      RenderingTests.Languages.cs: localized config, routing/cookie/Vary, rows per language),
                      QueryBudgetTests (QueryCounter: DbCommandInterceptor in ApiFactory counting commands of requests
                      with the X-Count-Queries header; public cache invalidation, BlockCount),
                      TranslationsTests (Phase 3 content translations), TranslateTests (fake ITranslator: auth, off,
                      targets, limits, 502),
                      BackupsTests (auth, settings, names, busy 409, 503 gate, invalid uploads, newer schema refused, leftovers,
                      browser leaving mid-restore),
                      WriteConflictTests (same new tag / slug / handle at the same moment),
                      NewsletterTests (batches run by hand, query budgets, series order, refusals, off = 404),
                      TwoFactorTests (set-up, login steps, lockout, fresh codes, resets; `StaffTwoFactor.cs` = client helpers incl. an authenticator),
                      DatabaseRoleTests (older install handed over, repeatable, new password),
                      TextBlockMigrationTests (own database, migrated from the schema before),
                      BackupRoundTripTests (real pg tools, own DB: backup → change → restore → undo, download/upload,
                      scheduled run + retention, crafted dumps run no programs; skipped without pg_dump)
                      (CollectingEmailSender + InMemoryBlobStorage test doubles in ApiFactory)
```
Run: `dotnet test --project api-backend/Tests/Tests.csproj` (needs Docker for the Testcontainers PostgreSQL).
No local SDK? See the `docker run ... mcr.microsoft.com/dotnet/sdk:11.0` recipe in the root `CLAUDE.md`.
New rate-limit policies need a high override in `Integration/ApiFactory.cs` (tests run from one IP).
Staff rows made by tests need `TotpConfirmedAt`, tokens for critical actions `twoFactorAt: DateTimeOffset.UtcNow`.
`ApiFactory` connects the app as a non-superuser role (`DatabaseRole`, as in compose); `AdminConnectionString` = superuser.
`ApiFactory` gives each factory its own `Backup:Directory` (temp, deleted on dispose) and removes `BackupScheduler`.
Tests that build their own `WebApplicationFactory` must add `ApiFactory.StorageSettings` (S3 start validation), and
`ApiFactory.Cms` (defaults + public auth on) when they call customer endpoints. `ApiFactory` registers `ApiFactory.Cms`.
Tests run on Microsoft.Testing.Platform (xunit.v3 4.x); the root `global.json` opts `dotnet test` into it.
Integration tests boot the real app against a throwaway Postgres container; unit tests mock the
DbContext. Root alias: `pnpm test:back`.

## Scripts
```bash
dotnet run                              # starts API, auto-applies pending migrations
dotnet build
dotnet test --project Tests/Tests.csproj  # MTP mode (see root global.json)
dotnet ef migrations add <Name>         # create new migration after entity changes
```

## OpenAPI contract generation
The committed contract `frontend/openapi/swagger.json` is regenerated on **every build** by
`Microsoft.Extensions.ApiDescription.Server` (csproj: `OpenApiDocumentsDirectory` →
`../frontend/openapi`; the `NormalizeOpenApiFileName` target renames the emitted
`api-backend.json` to `swagger.json`). `pnpm build:back` / `dotnet build` both trigger it.

The contract is **exact**, so the frontend uses the generated types as-is (no mapping layer):
`SupportNonNullableReferenceTypes` + `NonNullableReferenceTypesAsRequired` + `UseAllOfToExtendReferenceSchemas`
in `AddSwaggerGen` → non-nullable properties (value types included) are `required`, `?` ones `nullable`.
Declare DTO nullability deliberately. Enums on the wire (`PageStatus`, `ConfigFieldType`) carry
`[JsonConverter(typeof(JsonStringEnumConverter<T>))]` + lowercase `[JsonStringEnumMemberName]` → string
union in TS, same values in jsonb and in tests' `ReadFromJsonAsync`.

That generator (`dotnet getdocument`) boots the app in-process to enumerate endpoints, so
`Program.cs` detects it via `Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider"`
(`generatingOpenApi`) and relaxes startup when true: a dummy connection string, the dev JWT
fallback, no S3 options validation, and **skipping** migrations and the super-admin bootstrap. Production startup stays strict.

The root `Dockerfile`'s `api-build` stage builds with `-p:OpenApiGenerateDocumentsOnBuild=false`: the frontend package
ships the client generated from the committed contract (`frontend/src/api/`, CI checks both for drift), so the image
build doesn't generate anything. Contract change → `pnpm build:back` → `pnpm gen-api` → commit both.
