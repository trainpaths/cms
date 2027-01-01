# Architecture & Decisions

## Framework and instances
A developer setting up a site for a client controls blocks, the public look, fixed pages, site config fields and
public auth, but shouldn't own (or fork) the whole CMS. So this repo is a **framework** and every client site is an
**instance repo** importing it, the nb-ui model (split planned in issue #63; GitHub template `trainpaths/cms-starter`).
- **Frontend = source package** `@trainpaths/cms` (`frontend/`), installed from a git tag of this repo with
  `github:trainpaths/cms#vX.Y.Z&path:/frontend` (pnpm `path:` = git subdirectory). No build step: the instance's Vite
  compiles it. The instance owns `index.html`, `public.html`, `vite.config.ts` (`plugins: [cms()]`) and three entry
  stubs; everything else (admin SPA, editor, public app, renderer, nginx.conf) comes from the package.
- **API = prebuilt image** (`ghcr.io/trainpaths/cms-api:X.Y.Z`, Dockerfile target `api`): instances write no C#.
  Possible because the backend doesn't know block types (see Block contract): new blocks are frontend-only.
- **Renderer is built per instance**: its SSR bundle must contain the instance's blocks and overrides.
- **One version**: package tag = image tag (they share the OpenAPI contract). The generated API client is committed
  in the package, so instances don't need hey-api. nb-ui is a peer dependency pinned to a git tag: pnpm 12 blocks
  git-hosted sub-dependencies, so each instance lists it directly (same tag).
- **Extension points**: `src/blocks/<folder>/` (new or replacing built-in blocks), `src/templates/<name>.vue`
  (template pages), `src/overrides/<Name>.vue` (replaces the package's component of that name, resolved by `cms()`),
  `src/overrides/ui/` (nb-ui), `src/style.css` (site theme). Overriding internals couples an instance to file
  names: only SiteHeader, SiteFooter, NotFound, PageContent, NewsletterEmail, block Edit/View and nb-ui components count as stable
  (renames there = breaking release: minor on 0.x, major from 1.0). Instance code imports `@trainpaths/cms/editor`
  (edit side) / `/site` (views).
- **Instance config** `cms.config.json` (`publicAuth`, `newsletter`, `blocks.exclude`, `pages`), validated strictly on API start.
  The API is its only runtime reader (no frontend/backend default drift; `site.lang` and `theme.colors` are the keys
  the `cms()` Vite plugin applies at build time); the admin reads `/api/public/instance`. Pages it
  declares are seeded; their flags (template, locked, editable, footer) are **looked up by slug, not stored**: no
  migration, and dropping a page from the config just unlocks it. Locked (or template) = fixed slug, undeletable,
  re-seeded when missing. Templates render the page in the public app instead of the default layout and can read the
  site config (e.g. a legal page showing the owner's address); `editable: false` = template only, no blocks: hidden from
  the admin's Pages list and editor, still in the menu page picker.
- **Site theme scope**: the instance overrides tokens under `.site-theme` (public root, preview, editor canvas), so the
  editor stays WYSIWYG while the admin keeps the CMS look; in-canvas chrome uses `cms-*` tokens resolved at :root.
- **Upgrades**: bump the package tag and the image tag together; migrations auto-apply on API start, so an instance
  database can't be downgraded.
- `playground/` is this repo's own instance (workspace link): dev server, compose stack and e2e run against it.

## Storage: PostgreSQL `jsonb`, not MongoDB
gutenberg-copy stored pages in MongoDB. The template's auth (EF Core migrations, Testcontainers
Postgres tests, seeded roles) is built on Postgres, so running both databases would double the ops
cost for no real gain. Decision: **Postgres only**.

- Table `pages`: `Id`, `Title`, `Slug` (unique), `Status` (`Draft`|`Published`, stored as string), `Kind`
  (`Page`|`Post`, see Posts), `HeroMediaId`/`PublishedHeroMediaId` (posts),
  `Blocks` (**jsonb**, the whole tree), `CreatedAt`, `UpdatedAt`, `PublishedAt`, `CreatedById`/`UpdatedById` (FK → staff, SET NULL),
  plus the published snapshot (see Draft vs live).
- `Blocks` is mapped with a System.Text.Json **value converter** (camelCase, Web defaults) + ValueComparer,
  not Npgsql's dynamic JSON mapping — keeps it working with the EF InMemory provider used by unit tests.
- Size: a jsonb value can be up to ~255 MB and large values are TOAST-compressed out of line; real pages
  are KBs. Every save rewrites the whole column (same as the Mongo version did).
- Binary media never goes into jsonb — blocks store a media **id**; the bytes live in blob storage (see Media).

## Media: SeaweedFS (S3 API) behind the API
Chosen over MinIO (community edition archived Apr 2026, images pulled), RustFS (1.0 GA only Sept 2026)
and Garage (AGPL, no bucket policies/versioning): SeaweedFS is Apache 2.0, mature, one container, light.
- compose service `seaweedfs` (`server -s3`, volume `seaweed-data`). **Not published to the host**, on the internal
  `backend` network (see Networking); `-ip.bind=0.0.0.0` only means all interfaces of its own container;
  S3 credentials come from `S3_ACCESS_KEY`/`S3_SECRET_KEY` (→ SeaweedFS admin identity), anonymous S3
  access is denied. The master/filer/volume ports have no auth, so it must stay on the internal network.
- The API is the only client (`IBlobStorage` → `S3BlobStorage`, AWSSDK.S3, path-style; bucket created on
  first write). Any S3 store (R2, AWS, Azure via gateway) works by changing `Storage:S3:*` only.
- Files are served by the API at `GET /api/public/media/{guid}.{ext}` (anonymous, immutable 1-year cache,
  `CSP: default-src 'none'; sandbox`), so images are **same-origin**: no CSP change, no presigned URLs,
  and the store is never reachable from outside.
- Table `media_assets`: `Id`, `StorageKey` (`{id:N}.{ext}`, unique), `FileName`, `ContentType`, `Size`,
  **`Alt`**, `CreatedAt`, `CreatedById` (FK → staff, SET NULL), `Width`/`Height`, `VariantWidths`, `VariantsVersion`
  (Resized images below). Alt text belongs to the media object, not
  the block: edit once, every block showing the image updates.
- Uploads: staff only, ≤ 10 MB, type sniffed from **magic bytes** (JPEG/PNG/GIF/WebP/AVIF); the client's
  Content-Type and extension are ignored. **No SVG** (script risk on the app origin). At most 64 megapixels, read from
  the header before anything decodes the file (a few KB can hold an image that takes GBs of memory).
- **Metadata is removed before storing** (`ImageMetadata`): the original is public, and a phone photo says where it was
  taken. JPEG, PNG and WebP lose EXIF (GPS, camera, preview image), XMP, IPTC, texts and whatever follows the end of the
  image (phones append second images with their own EXIF, videos). Only the file's structure is rewritten, the image isn't
  encoded again. Kept: ICC profile, transparency, animation, and the EXIF **orientation** in a block of its own, else phone photos
  lie on their side. The code lists what stays, so unknown blocks go too. Lost with it: the HDR gain map of newer phones (sits
  behind the image), those photos show in normal range. A damaged file is cleaned as far as it can be read, never rejected
  for it. `Size` = the stored file. Not covered: GIF, AVIF, and files stored before v0.8.9 (upload them again).
- Blocks reference media via their `mediaId` attribute (image and card; one image per block). `PageDetail`/`PublicPage` include `media[]` (`MediaRef`: id, url, alt, pixel size, variant widths) for every referenced id, so
  a page renders without extra requests. Deleting media removes blob, variants + row; blocks still pointing at it
  render nothing (editor shows "deleted" placeholder). No usage tracking yet.

### Resized images (issue #109)
Visitors get a WebP about as large as the image is shown; owners upload what they have, the original stays stored.
- **Variants**: WebP (quality 80) at 320/640/960/1280/1920 px (`ImageVariants.Widths`), key `{id:N}-{width}.webp`, same
  public route and year-long cache. Fixed widths only, so nobody can make the server render others. **Never
  upscaled**: the first width above the original's holds the image at its own size (a 1306 px PNG has a `-1920.webp` of
  1306 px), else big screens would fall back to the multi-MB original. A file that wouldn't be smaller than the original
  is left out; then `srcset` ends with the original.
- **Served as uploaded**: GIF, animated WebP and PNG (a resized copy would stand still), AVIF (Skia can't decode it; its
  size is unknown too), damaged files.
- **Made at upload** rather than on first request (that needs a lock, a cache and public requests that cost CPU), one image
  at a time (`MediaVariantQueue.Gate`: a 64 MP image takes 256 MB while decoding). Failing variants don't fail the upload.
- **`MediaVariantWorker`** makes them for every row with `VariantsVersion` below `ImageVariants.Version`: media from before
  the feature (0), after a restore (reset to 0), uploads that couldn't, and all media when the version is raised (other widths
  or quality). Pages use the originals until then and are re-rendered once at the end (`Refresh()`).
- **The row says what exists** (`VariantWidths`, set after the files are stored), so no page links to a missing file. A row
  deleted meanwhile: the files are removed again.
- **Library: SkiaSharp** (Dec 2026; MIT, native code BSD, one 12 MB library, few decoders). NetVips was ~30% faster and
  rotates by EXIF itself, but its native library is LGPL-3.0 and brings SVG, TIFF, HEIF... decoders; Magick.NET had 165
  published advisories. SkiaSharp ships native files for every platform: the Dockerfile builds for the current one only.
  EXIF orientation is applied by our code (`Orient`); the one in a PNG isn't read by Skia.
- **Frontend**: `<MediaImage>` / `src/lib/images.ts` (`srcset`, `sizes`, `width`/`height`, lazy loading); the first image in a
  page's first three blocks, or a post's hero, gets `fetchpriority="high"`. og:image is the largest variant up to 1280 px.

## Networking (compose)
- Two networks: `backend` (`internal: true`: no egress, no other containers) holds postgres + seaweedfs; the api joins
  `backend` and `default` (renderer, frontend, SMTP egress). The renderer only receives POSTs from the api.
- Only frontend (`FRONTEND_PORT`) and api (`API_PORT`, for `pnpm dev`'s Vite proxy only) publish ports, both on
  **127.0.0.1**: Docker-published ports bypass host firewalls like ufw, so `0.0.0.0` would expose them.
- Production: a reverse proxy on the host (TLS) → `127.0.0.1:FRONTEND_PORT`. Its connections reach nginx from the
  Docker gateway, so `nginx.conf` trusts X-Forwarded-For from `172.16.0.0/12` (`real_ip_recursive`: the rightmost
  untrusted entry = the visitor) and passes only that IP on; the API's `ForwardedHeaders:KnownNetworks` trusts nginx.
  Without this every visitor would share the gateway IP and one rate-limit bucket. X-Forwarded-Proto from the proxy
  is passed through. The host proxy must set X-Forwarded-For (Caddy does by default; nginx: `$proxy_add_x_forwarded_for`).
- nginx reaches the api through `upstream cms_api` with `resolve`: the address is looked up again every 10 s. Looked up
  only at start, a recreated api left nginx on the old address, which another container may own by then (all pages 404,
  logins sent to the wrong service). The site also starts while the api is down.
- nginx compresses also when the host proxy sends `Via` (`gzip_proxied any`): Caddy does, and by default nginx then sends
  everything uncompressed.
- Every service's logs are capped (`x-logging`: 5 × 10 MB); Docker's default has no limit.
- Hardening: every service has `no-new-privileges` and `cap_drop: [ALL]`; all processes run as non-root users (api
  1654, renderer node, frontend nginx 101, postgres 70, seaweedfs 1000). Only the postgres/seaweedfs entrypoints run
  as root briefly (chown their data dir, then drop) and keep CHOWN/DAC_OVERRIDE/FOWNER/SETUID/SETGID; backups-init keeps CHOWN.

## Database roles
- The api connects as its own role (`DB_APP_USER`, default `cms_app`): owner of the `public` schema, **no superuser**. Why:
  restoring an uploaded backup runs the SQL in it, and a superuser's SQL can start programs in the database container
  (`COPY … FROM PROGRAM`) or read its files. psql's own shell commands (`\!`, they would run in the api container) are
  blocked by pg_restore's `\restrict`. Both are pinned by `BackupRoundTripTests`.
- `POSTGRES_USER` (`DB_USER`) has to be a superuser, so the one-shot `db-init` service creates the other role: the api image
  with `--setup-database-role` (`Services/DatabaseRole.cs`), the only container besides postgres that gets `DB_PASSWORD`. In the api
  image rather than an init script of the postgres image: those run only on an empty volume, and instances would need a
  copy. It runs at every start, so older volumes are handed over (tables of `public` change owner) and a new
  `DB_APP_PASSWORD` applies.
- The role may create schemas in its database (a restore drops and creates `public`), not databases or roles.
- Without `db-init` (an instance's older `compose.yaml`) everything still works as a superuser; the api logs a warning at start.

## Backups: one archive = pg_dump + every media blob
Super admins (Profile → Backups) back up on demand or on a daily/weekly/biweekly/monthly schedule, and restore; staff can also export
single pages as JSON (`lib/pageExport.ts`, `POST /api/pages/import`, always a new draft). Code: `api-backend/Services/Backup/`.
- **Archive** `/backups/<auto|manual|pre-restore|upload>-yyyyMMdd-HHmmss.tar.gz`: `manifest.json` first (format,
  version, CMS version, newest EF migration, media count; the list reads only this entry), `db.dump` (`pg_dump -Fc`),
  `media/<storageKey>` per blob, `missing-media.json` when blobs were gone. The folder is the source of truth (no table).
- **Where**: fixed container path (`Backup:Directory`); the instance's compose file decides the host side
  (`BACKUP_DIR` bind mount, default `./backups`; the one-shot `backups-init` service chowns it to the api's uid 1654,
  as Docker creates a missing folder as root). The app can't change its own mount, so the admin only shows it.
- **Why the API runs pg_dump** (postgresql-client-19 in the image) instead of a DB-level or volume snapshot: works the
  same against a managed Postgres and any S3 store; blobs go through `IBlobStorage`, never SeaweedFS internals.
- **Consistent backup**: a REPEATABLE READ transaction exports its snapshot (`pg_export_snapshot()`), reads the media
  keys and runs `pg_dump --snapshot=…` while open, so dump and key list are the same instant. A blob deleted before it's
  copied is listed in `missing-media.json` (no lock on media deletes). Written to `.partial`, renamed when complete; what a
  crash leaves (`.partial`, `.work/*`: a database dump each) is deleted at the next start.
- **Originals only**: resized variants aren't in the archive, a restore marks all media as to do and the background job
  makes them again (so archives from before variants existed restore the same way).
- **Left out** (`BackupTables.DataExcluded`): rows of `backup_settings` (the schedule survives a restore),
  `refresh_tokens`/`verification_tokens` (everyone signs in again) and `rendered_pages` (re-rendered).
- **Restore**, under one lock (backup/restore/upload/delete never overlap, busy = 409): read the whole archive (damage
  shows before anything changes) → refuse a newer schema (manifest migration unknown to this build) → `pre-restore`
  backup (the undo) → maintenance gate (every other `/api` request 503) → upload the archive's blobs (GUID keys:
  additive, harmless if the next step fails) → `DROP SCHEMA public CASCADE; CREATE SCHEMA public;` + `pg_restore -f -`
  piped into **one** `psql --single-transaction` (all or nothing; psql's input closes only after pg_restore succeeded,
  since end of input commits) → clear Npgsql pools → set the database up like at a start (`DatabaseSetup`: migrate, super admin,
  locked config pages, main menu; older backups catch up) → write the schedule back →
  mark all media as without variants → delete blobs no restored media row references (variants: by the id in their name) →
  re-render everything (and once more when the variants are ready). From the schema swap on it runs to the end even when
  the browser disconnects: stopping there would leave an old schema without its migrations.
  Not `pg_restore --clean`: it drops only what the dump has, so tables of newer migrations would survive and break the
  migrate. The DB user must own the `public` schema (see Database roles).
- **Schedule** (`BackupSchedule`, UTC): daily (time), weekly (weekday), biweekly (every 14 days from the first
  matching weekday after saving: the save is the anchor), monthly (day 1-28, so every month has it). A slot counts once
  it passed after the last run *and* after the settings were saved (turning it on at 10:00 with a 03:00 slot waits for
  tomorrow); downtime catches up with one run. Retention deletes only `auto-*` archives. `BackupScheduler` checks every
  minute; it also deletes **every** archive stored more than 2 years ago (`MaxAgeYears`, by the time in the file name,
  so an uploaded old backup counts from its upload).

## Site config: fields + groups shaped by the instance config
Sites want different info (firm, address, hours, VAT ID, socials...), and the site's *code* (footer, templates)
needs to find it. So the developer defines the shape in `cms.config.json` and the owner fills it in ("Configuration"):
- **Fixed fields**: one value each, e.g. the core `firmName` (page titles use it) or an instance's `vatId`.
- **Groups**: ordered key/value entries the owner adds, removes and reorders: the core `contact` group (address,
  phone, email presets; custom entries allowed), the core `socials` group (instagram, linkedin, facebook links, no
  custom entries, none to start with: every site had the same instance group) and instance groups (e.g. opening hours).
  An instance group with a core key replaces it (a site with XING defines its own `socials`).
  Presets fix key + type; the owner may retitle them ("LinkedIn" → "Follow us"): an own `title` is stored apart from the
  key, so code still finds the entry by key, and an untouched title keeps following the preset's translated label (an
  own title is one text for all languages). Custom entries (if `allowCustom`) carry the owner's own name and type; `required` presets
  can't be removed. Keys are unique per group (a second phone = custom entry "Mobile"), so lookups stay unambiguous.
- Instance code reads two typed maps from the API contract: `config.fields.firmName`, `config.groups.socials`
  (entries `{ id, key, label, type, value, address, title }`, `label` = the title to show); no per-instance codegen. Helpers in `@trainpaths/cms/site`
  (`firmName`, `configEntry`, `filledEntries`, `addressLines`, `entryHref`, `entryText`) and the `SiteConfigEntry`
  component (one entry's value, as the footer shows it).
- Storage: one jsonb `Values` column of a singleton row (`site_config`); reads fit it to the current schema (the
  developer may change it after values were saved), writes are validated against it.
- `type` (`text`|`email`|`phone`|`link`|`address`) is a rendering hint: input type, mailto/tel/link, address lines.
  Link values must be absolute http(s) (rendered as `href`; `https://` is added when missing). The default footer shows
  logo, firm name, contact and the filled socials (icon + title); other groups appear where the developer places them (SiteFooter override, templates).
- Only what the system itself consumes gets a dedicated column: `LogoMediaId` (public footer, later the public
  nav) and `IconMediaId` (public favicon), both FKs to `media_assets` with ON DELETE SET NULL. Both are picked
  from the media library, so raster only (no SVG, same reason as media).
- Two icons: the admin/CMS icon is the package's `public/favicon.svg`; public pages swap in the site icon.

## Menus: jsonb tree with page ids, resolved on read
A menu (`menus`) is one row with its item tree in a `jsonb` column (same value-converter pattern as blocks): it is
always edited and saved as a whole, and the public site reads it as a whole. Items reference pages by **id**, not slug,
so renaming a slug or title never breaks a menu; `GET /api/public/menus/{handle}` resolves ids to the current slug/title
and leaves out drafts and deleted pages (no FK from jsonb, so deletes are handled at read time). In the editor an
item is just label + optional link: typing a page's path (`/about`) stores the page id; anything else is a URL, either
absolute http(s) or a same-site path (rendered as `href`/RouterLink; `//host` and other schemes rejected). A menu's only identifier is its **handle** (kebab-case, normalized from
what the owner types, immutable after creation because site code loads menus by it); there's no separate display name,
it would only duplicate the handle. `main` is seeded and undeletable because the public header (`SiteHeader.vue`)
renders it. Nesting ≤10, ≤200 items.

## Tags: normalized tables
Tags are shared across pages and need counts ("most popular") and lookups, so they're rows (`tags`) with a
`page_tags` junction rather than a jsonb array on the page. Tags are single words (no spaces); the name is normalized before
it's stored (trim, lowercase) so one unique column suffices. Tags without pages are deleted (one `DELETE`) after a tag write/page delete that removed one,
so autocomplete only offers tags in use. Setting tags doesn't bump `UpdatedAt` (the pages list sorts by it).

## Posts: pages of kind `post`
Sites need blog-like posts (hero image, text, categories, lists of cards). A post is a **page with `Kind = Post`**
(column, string, fixed on create), not a second table: it gets slugs (one namespace, `/{slug}`, so routing, nginx and
the renderer are unchanged), draft/live, publish, tags, translations, export/import/duplicate, menus and rendering for
free. Rejected: a `posts` table (every page feature twice) and `/posts/{slug}` URLs (a second public route through
nginx, the HTML endpoint, the renderer keys and the language prefixes, for a cosmetic path).
- **Fixed layout**: hero image + title + date + tags + text blocks (`PostContent.vue`, a stable override point). The
  editor shows the hero above the text and offers only text blocks (`POST_BLOCKS` in `stores/editor.ts`); the API
  doesn't restrict block names (it never knows block types).
- **Hero** = `HeroMediaId` (working copy) / `PublishedHeroMediaId` (snapshot): content like the title (publish copies
  it, `HasUnpublishedChanges` compares it), resolved into `media[]` like block images, no FK (a deleted image renders
  nothing, as in blocks). `UpdatePageRequest.heroMediaId`: id or `""` to remove; pages reject it.
- **Text** = Text blocks (see Rich text): hero + blocks, nothing else. A new post starts with an empty one. It was a field of its
  own next to the blocks once (`Page.RichText`, until the migration `TextBlockInPosts` moved it into the first block, with its
  translations and their source hashes; `parsePageExport` does the same for old export files).
- **Categories = tags** (live, no snapshot): post lists filter by them.
- **External post** = `ExternalUrl` (working copy) / `PublishedExternalUrl`: only a card that leads to another website. Set on
  create and never on or off again, so "has a page" is one stable condition (`PageQueries.WithPublicPage`): no public HTML or
  state (404), no render, no sitemap entry, no menu link, no blocks; post lists and the newsletter email link to the address. Its
  slug is an internal name, generated as `external-…` so it takes no page's address. Edited in the posts list's modal, not the editor;
  saving a published one publishes and keeps `PublishedAt` (a corrected typo doesn't move the card to the top). Not a third
  `PageKind`: hero, tags, lists, export and announcements are a post's.
- **Post lists render from the state**: every published post as a summary (`PublicPostSummary`: title, slug, hero,
  externalUrl, description = meta description else the first paragraph, cut to the same 200 characters (`PublishedExcerpts`, written on
  publish, so no blocks are loaded), tags, publishedAt; newest first) rides in `RenderState` /
  `PublicStateResponse` (`posts`) and `PublicCache` (per language), so a list is server-rendered like the menu, not
  fetched. A change a card shows (post published/unpublished, live content or slug, a published post's tags) →
  `Refresh()` (quiet re-render of everything + `data-refresh`, `PageUpdate.PostsChanged`). The HTML embeds them only when
  something on the page read them during the server render (`wasRead` in `stores/posts.ts`), else the client loads them with
  the first navigation or when something reads them: embedded everywhere, 200 posts added 50 KB to every page. Fine for a
  site's posts (hundreds); thousands would want paging in the API instead of the full list.

## Page fields: per-page settings declared by the instance
Instances need per-page data the CMS has no concept for (a site's footer choice and footer image). Rather than adding
each such concept to the CMS, the instance declares **page fields** (`cms.config.json` → `pageFields`: key, label,
type text/image/checkbox/select, hint, options, group, default) and gives them meaning in its templates/overrides.
- Stored as `Page.Fields` jsonb (key → value, filled ones only) with a snapshot `PublishedFields`: content like the
  hero (publish copies, `HasUnpublishedChanges` compares order-independently). `UpdatePageRequest.fields` replaces them;
  import fits away keys this site doesn't declare, duplicate copies; seeded pages take the config's `fields`.
- Validated on write (`PageFieldValues.Normalize`: known keys, checkbox true/false, select one of its options, image a
  media id), fitted on read (`Fit`: removed fields/options disappear). Image values resolve into `media[]`.
- Public: `PublicPage.fields`; `SiteHeader`/`SiteFooter` get the shown page as `page` (public app + admin preview).
- `default` / `postDefault` only tell the editor what to show for an empty value; it is neither stored nor filled in, so
  the instance's code keeps deciding.
- Values aren't localized (one per page). Rejected: footer variants as a CMS feature (#90): too site-specific.

## Rich text: a typed document inside a block
Text with bold, links and headings lives in the **Text block** (named `paragraph`, key `text`), for pages and posts.
- **Format**: the editor's (Tiptap) JSON document, limited to a small typed schema (`RichTextNode`): nodes `doc`, `paragraph`,
  `heading`, `horizontalRule`, `text`, `hardBreak`; marks `bold`, `italic`, `underline`, `link`; attributes `level` (2-4: the
  page title is the only `h1`, "Heading 1" is an `h2`), `textAlign`, `href`. The API rejects anything else and the public site
  renders it with Vue components. Rejected: an HTML string (needs a sanitizer on every write and `v-html` on the public
  site). No lists, images, quotes or colours in it: those stay blocks. Newsletter emails use the same format and editor.
- **One text block**, no plain paragraph next to it: it would save visitors nothing (they never load Tiptap) and owners would
  have to rebuild a paragraph to make one word bold.
- **Strings stay valid.** `text` is a document or a plain string (content from before, seeds, exports, `cms.config.json`),
  converted when read (`toRichText`: blank line = new paragraph, line break = `hardBreak`, the old `alignment` attribute = the
  paragraphs' `textAlign`) and saved as a document on the first edit, never by opening the page. Same key on purpose: a
  translation may still be a string while the default is a document, and the overlay stays one line.
- Compared as text: the hash a translation records is of the string as it is, or of the document's canonical JSON
  (`textSource`). `jsonb` reorders keys, so the editor puts documents in canonical order when it loads a page.

## Block contract (frontend ⇄ API ⇄ DB)
```json
{ "id": "nanoid", "name": "card", "attributes": { "title": "Hi", "level": 2, "open": true },
  "translations": { "de": { "title": "Hallo" } }, "innerBlocks": [] }
```
- `translations` (optional, omitted when empty): per language code (`^[a-z]{2,3}$`), the same values as
  attributes. Empty languages are dropped on write; codes need not be configured (removing a language from the config
  and adding it back keeps its text). Public reads never contain it (`PublicPageService.Localize`).
- `translationSources` (optional, same shape, string values ≤ 16 chars): per translation, the editor's hash of the
  default text it was made from (outdated check); opaque to the API, never public. Page translations carry the same in
  `sources` (`{ title, metaTitle, metaDescription }`, "" = none).
- The backend does **not** know block types. It validates structure only (`PageBlocks.Validate`):
  non-empty `id` (≤64), `name` matches `^[a-z0-9-]+$`, attribute (and translation) values are string/number/boolean
  or a **rich text document**, depth ≤ 10, ≤ 2000 blocks. Explicit JSON nulls for `attributes`/`innerBlocks` are normalized to empty.
- A document (`RichTextNode`, see Rich text) is the one object allowed as a value: checked and normalized by
  `RichText.Normalize`, its limits counted per page and language, one without content stored as `""`. Any other object
  is a 400. `HasUnpublishedChanges` compares trees independent of key order: `jsonb` reorders the keys.
- Adding a block type is therefore frontend-only (see `BLOCK_SYSTEM.md`).

## Draft vs live (save ≠ publish)
Owners must be able to keep working on a published page without exposing half-done edits, so a page has two copies
of its **content** (title, meta title, meta description, blocks, title/meta translations): the **working copy**
(`Title`, `MetaTitle`, `MetaDescription`, `Blocks`, `Translations`) that every save writes, and the **published
snapshot** (`PublishedTitle`, `PublishedMetaTitle`, `PublishedMetaDescription`, `PublishedBlocks`,
`PublishedTranslations`; null title/blocks = never published).
- Slug and tags have no snapshot: routing/organisation, live right away (a slug change on a published page re-renders).
- Save (`PUT` with content) never touches the snapshot. Publish (`status: published`, also on an already published page
  = "publish changes") copies working copy → snapshot, sets `PublishedAt` (a published external post keeps it), re-renders. Unpublish (`status: draft`) only
  flips the status: the snapshot stays (cheap, allows a later diff), a republish copies the then-saved working copy.
- Everything public reads the snapshot: `PublicPageService.Live` (public page/state endpoints, renderer input), menu labels
  and footer links (`PublishedTitle`), the render worker's title check. The editor and the admin preview read the working copy.
- `HasUnpublishedChanges` (stored bool, in `PageSummary`/`PageDetail`): published and the working copy differs from the
  snapshot (block trees compared as JSON, translations per language); recomputed on every content/status write, so
  lists don't compare trees. A translation-only edit counts.
  Saving the live content back clears it.
- Page states in the editor: **Unsaved** (client-side dirty), **Draft**, **Published**, **Published · unpublished
  changes**. Publishing always publishes the *saved* state: the controls are disabled while there are unsaved edits.
- Seeded pages start published with snapshot = working copy (no pending changes).

## Auth model
- Two apps, split by audience: the **admin SPA** (`/admin*`) is staff-only (site owners); everything the website's
  visitors use, customer accounts included, is the **public site** (server-rendered, see Public pages → Customer
  screens). Why: the visitor's login and account pages should load as fast as the site, in its layout and theme, and
  a customer has no business in the admin chrome.
- Editor endpoints: `[Authorize(Policy = StaffOnly)]`. Admin router: every `/admin*` route has `meta.requiresStaff`
  (`authStore.authType === 'staff'`); a customer session there → full page load to `/`.
- Customer accounts only with `publicAuth` in the instance config (default off): otherwise the customer auth API
  answers 404 (`[PublicAuthGate]`), the public site has no screens (`/login` is an unknown page) and the main
  menu seed has no Login link. Reserved slugs stay reserved either way.
- **User management** (Profile → Users, `UserAdminService`): super admins manage admins (`/api/staff`) and customer
  logins, normal admins see and block customer logins only (`/api/customers`, 404 without `publicAuth`), deleting one
  takes a super admin. Nobody can demote, block, reset or delete themselves, so an active super admin always remains.
- **Temporary passwords**: staff has no email flow (must work without SMTP), so a super admin sets the password of a new
  or locked-out admin and passes it on; `Staff.MustChangePassword` forces a change at the next login. Enforced by the
  API: the access token carries a `pwd_change` claim, refused by every staff policy except `StaffSession` (`/me`,
  `/change-password`). A claim, not a query, so the editor's requests cost nothing extra. A site's own service that checks
  CMS tokens itself must refuse the claim too (INSTANCE_GUIDE → Users).
- **Two-factor login**: every staff account, see the next section.
- **Blocked accounts**: blocking, a role change and a password reset revoke the refresh tokens, but an access token lives
  up to 15 more minutes, long enough to deface the site or, as a super admin, to create a new account. So `StaffOnly` and
  `SuperAdmin` also check the account in the database (`ActiveStaffRequirement`), reads included (drafts aren't public):
  one primary key lookup per staff request, no version stamp in the token and no cache that would bring the delay back.
- Public reads: `GET /api/public/pages/{slug}` is anonymous and only returns **published** pages (404 otherwise), as
  their published snapshot.

## Two-factor login (staff)
Every staff account needs an authenticator app (TOTP, RFC 6238: app and server share a secret, both compute the code from it
and the time) or one of 10 recovery codes. Not email codes: staff must work without SMTP. Code: `Services/Auth/TwoFactor/`.
- **Two steps**: `login` with the right password returns no session but a challenge (`verification_tokens`, `StaffLogin`,
  5 min, hashed); `login/verify` takes it with the code. The session lasts as before (30 days).
- **No 2FA yet** (new account, upgrade, reset): the password alone gives a session whose token carries `2fa_setup`, refused like
  `pwd_change` by every policy except `StaffSession`. `ActiveStaffRequirement` checks `TotpConfirmedAt` too, so older tokens are
  no way around it. The temporary password comes first. Weak spot by nature: until the set-up the password is enough.
- **Set-up needs the live refresh cookie**, not only the access token: that one outlives a reset by up to 15 minutes, and
  whoever lost the account could connect their own phone in that time. A new secret is pending until its first code.
- **A code works once** (`TotpLastStep`), ±30 s of clock difference. Checks run under the account's row lock, so parallel
  requests can't use a code twice or guess past the limit.
- **At rest**: secrets AES-GCM encrypted, recovery codes keyed hashes, keys derived from `TWO_FACTOR_KEY`: a stolen database
  or backup is not enough. Not the JWT key, which must stay free to rotate. Unreadable secrets (another key, a backup of
  another server) count as "no 2FA yet"; nothing is deleted, so the right key brings them back.
- **Fresh code**: `[RequireFreshCode]` refuses critical actions (backup download / upload / restore / delete, new admin, role change,
  someone's password or 2FA reset, new phone, new recovery codes) without a code from the last 10 minutes: 403 with
  `code: two_factor_required`, the admin asks and repeats the request. Kept as `refresh_tokens.TwoFactorAt` + the `2fa_at` claim.
- **Ending all sessions** (new password, block, role change, 2FA set-up or reset, restore) also ends the access tokens: they would live
  on for up to 15 minutes, with a fresh code in them. `Staff.SessionsEndedAt` against the token's `iat`, in the query of
  `ActiveStaffRequirement`; 401, not 403, so another tab of the session that goes on refreshes. Logging in takes the row lock after
  the password check for the same reason: a login under way must not outlive the set-up or a new password.
- **Lockout** (`LoginLockout`): 5 wrong in a row → 1 min, doubling up to 15. Two counters: wrong *codes* lock for everyone
  (only someone with the password gets there), wrong *passwords* lock except for networks the account has sessions from.
  Anybody can send wrong passwords, a plain lock would let a stranger keep the owner out. Limits: a stranger who keeps trying does
  lock the owner out on a network without a session of the last days, and everybody right after a restore (sessions aren't in
  backups). Open sessions go on, but a code lock also stops their critical actions. A code that was already used is refused
  without counting.
- **Lost phone**: recovery code, a super admin (`DELETE /api/staff/{id}/2fa`), or on the server `--reset-2fa <email>`. The password
  stays and is enough until the set-up: somebody else may know it → new password first.
- **Restore** brings the 2FA state of the backup back: from before 2FA everybody sets it up again, a phone replaced since works again.
- A phishing page that passes a code on live still works; passkeys would stop that (not built).

## Slugs and the public route
- Public URL is `/{slug}` (clean, single segment). vue-router ranks static routes above `/:slug`, so app
  routes always win; the API additionally rejects `PageSlugs.Reserved`
  (customer screens `login`, `register`, `forgot-password`, `reset-password`, `verify-email`, `user` (account pages
  `/user/*`), then `dashboard`, `admin`, `api`, `health`, `assets`, `_diagnostics`). **Adding a top-level frontend
  route? Add its first segment to `PageSlugs.Reserved`.**
- Slug rules: kebab-case, 1–100 chars. Omitted on create → generated from the title, de-duplicated with
  `-2`, `-3`…; a reserved generated slug gets `-page`. An explicitly taken slug → 409.
- Slug changes are saved separately from content (`PUT` with only `slug`) so a bad slug never blocks autosave.
- `PageSlugs.Reserved` also routes requests: nginx sends every single-segment path to the API's HTML endpoint, which
  answers customer screens itself and the other reserved ones with the admin SPA (see Public pages). A frontend route
  missing from the list gets a 404.
- On a localized site the language codes are reserved too (`PageSlugs.Validate`: `/de` is the German home); a
  title that slugifies to one gets `-page`. A page that already had a newly configured code as slug is unreachable:
  logged as a warning on startup, never renamed automatically.

## Public pages: rendered when content changes (Vue SSR, no Nuxt)
Why: an SPA shows nothing until JS boots and the page is fetched (~2–3 extra round trips, LCP ~2–3.5 s on
mid-range mobile vs ~1–1.5 s with HTML), and link-preview scrapers (Slack, WhatsApp, LinkedIn...) run no JS, so
every shared link looked the same. Nuxt was rejected (second framework/server for the whole app); C# rendering
(Razor) was rejected because every block would need a second view.
```
staff save ─► API IRenderQueue ─► RenderWorker ─POST /render─► renderer (Node, frontend/server/render-server.js)
                                       └─► rendered_pages (Postgres) ◄─ PublicHtmlController ◄─ nginx ◄─ visitor
```
- The public site is a separate small Vue app (`frontend/src/public/`, template = the instance's `public.html`) built from the same
  view components as the editor preview, rendered with `vue/server-renderer` and **hydrated** in the browser
  (client navigation between public pages fetches `/api/public/pages/{slug}`). It ships no editor code.
- Render triggers (controllers call `IRenderQueue`): saves of the working copy render nothing; publishing changes or a
  slug change of a published page → `Page(id)`, plus `Refresh()` when the live title/slug changed (menus and footer show
  those). Publish/unpublish (status change) → `Page(id)` + `Refresh()`, delete → `Refresh()`. The
  refresh marker is always set at save time: a page loaded before the worker picks the job up would otherwise show the
  old menu without the client refresh. (The worker still widens a one-page job to all when the page left/joined the
  public site or its title/slug differs from what it was rendered with: safety net.) Main menu,
  site config, media alt edit/delete → `Refresh()` (all pages, quietly); other menus, a media rename and uploads render nothing (not in
  stored HTML). Variants made in the background → `Refresh()`. Backup restore → `All()`. Debounced 1 s.
- **Freshness** (`RenderStatus`, in memory: assumes **one API instance**):
  - Own content changed (`Page(id)`): that page's stored HTML is stale right away; until re-rendered the API serves the
    client-rendered shell (`/public.html`, fetches live data), so the edit is visible immediately.
  - Something around the body changed (menu, footer, head tags, publish state of another page, media): stored HTML
    keeps being served while a **quiet re-render** runs. HTML rendered before the change gets `data-refresh` on its
    `#__STATE__` (string replace on the response, ETag suffix `-r`), and the public client then refetches the main menu
    and site config after hydration (one `GET /api/public/state`, `public/refresh.ts`), so header/footer show the
    change right away. Unmarked pages
    (the normal case) cause no extra requests. Crawlers see the old menu/head tags for a few seconds; a click on a link
    to a just unpublished/renamed page can 404 in that window; a deleted image is broken until re-rendered.
    Splitting the header into its own stored fragment was rejected (separate Vue app, active link after mount, split
    state, breaking `public.html` change for instances).
  - `All()` (restore only) marks everything stale: `rendered_pages` isn't in backups, but a render in flight during
    the restore could store pre-restore HTML afterwards.
- **Public cache** (`PublicCache`, in memory, same one-instance assumption): resolved public menus by handle + the
  site config, per language; a miss loads every language in one go (same queries, only page titles differ), read by the public menu/site-config endpoints and every render batch. `Refresh()`/`All()` invalidate it
  (they already fire on every write that changes the main menu, the site config, a page title/slug, publish state or
  media), `MenusController` on any menu write (other menus don't go through `Refresh()`). Entries carry a generation, so
  a load racing an invalidation is never served. Stored HTML/page JSON is deliberately **not** cached: the stored-HTML
  lookup is one indexed query (page + current `rendered_pages` row joined).
- **Batched writes:** the worker processes pages in chunks of 20: pages + media refs in two queries, existing row keys in
  one (rows are updated without reading the old HTML), one `POST /render` per page and language (Node renders one at a time; a batch endpoint would hit the 4 MB body limit), one
  commit per chunk (a page is fresh once its chunk commits). An FK violation (page deleted mid-render) falls back to
  row-by-row for that chunk. The log line `Rendered {n} public page(s) in {k} language(s) in {ms} ms` shows what a full render costs.
- **Languages:** `rendered_pages` is keyed `(PageId, Lang)` (code); every page, the not-found page and the screens
  render once per configured language (`RenderState.lang`), all languages of a page go stale together (freshness and
  the refresh marker are per page). The widen check compares the default language's row only. A full render deletes
  rows of languages no longer configured; a language added to the config counts as missing HTML (version check: current
  rows in configured languages < published pages × languages, two counts).
- **Deploys:** stored HTML names hashed asset files of its build. The renderer reports a version (hash of
  template + SSR bundle); only HTML of the current version is served, and a version change re-renders everything
  (periodic check, 60 s; also on API start). The not-found page lives in memory (re-rendered with everything).
- **Customer screens** (with `publicAuth`): `/login`, `/register`, `/forgot-password`, `/reset-password`,
  `/verify-email` and the account pages `/user/profile`, `/user/password` are routes of the public app
  (`src/public/screens/`, lazy chunks), rendered like the not-found page: in memory (`RenderStatus.Screens`), once per
  full render with the current menu/config, so a menu change re-renders them; they get the refresh marker like stored
  pages and are served only while their renderer version is current. They show the same HTML to everyone: the redirect
  query, a reset token and the session are read after hydration; account pages render a shell and load the user once
  `ensureSession()` confirms a customer (else → `/login?redirect=…`). Login/register navigate back client-side to the
  page the visitor came from (the router adds `?redirect=` when leaving a page for them; `safeRedirect` allows
  same-site paths only, never a guest screen or `/admin`). The header's `/login` menu item reads "Account" for a
  signed-in customer (client-only, from the `auth_type` hint and the auth store).
  `publicAuth` is checked on the server only: the worker renders screens and `PublicHtmlController` serves them only
  with it on; off, a screen path gets the not-found page. The public app always has the screen routes and finds out
  from the embedded state: on the first navigation a screen route whose `slug` isn't that screen's (it's `not-found`)
  becomes the catch-all route under the same URL, so it hydrates as not-found. (Left open: with public auth off, a
  client-side link to `/login` the owner adds to a menu shows a form whose API answers 404.) One list of screen slugs in three
  places, kept in sync: `src/public/screens/index.ts` (Vitest checks it against `server/screens.js`, read by dev SSR)
  and the API's `PublicScreens`. The newsletter's link pages (`/newsletter-confirm`, `/newsletter-unsubscribe`) are screens too, on
  with the newsletter instead of `publicAuth`.
- **Routing:** nginx proxies `^/(?!api/)([a-z]{2,3}/)?(user/)?[a-z0-9-]*$` (incl. `/`) to `GET /api/public/html/…`
  (`{slug}`, `user/{name}`, `{lang}/{slug}`, `{lang}/user/{name}`).
  Responses: stored HTML (ETag, `no-cache`), a customer screen (`no-cache`), 404 + rendered not-found page (unknown
  slug, unknown `user/*`, screens with public auth off), 301 `/home` → `/`, or `X-Accel-Redirect` to `/index.html`
  (other reserved slug → admin SPA) / `/public.html` (no fresh HTML). Admin-SPA links to `home`/`public-page` are full
  page loads; so are public-app links into `/admin`. Below `/admin/` nginx falls back to `/index.html` itself.
- **Everything else** that isn't a file (`/foo.php`, `/.env`, `/a/b/c`, `/about/`) → `GET /api/public/not-found/{path}`: the
  rendered not-found page, status 404, in the language of the path's prefix. An endpoint of its own because the pages' one
  only knows paths of the shapes above and may redirect. Before, these got the admin SPA with status 200: scanners
  reported a readable `/.env`, search engines could index such addresses.
- **Crawlers:** `/robots.txt` + `/sitemap.xml` come from the API (`SitemapController`, a query per request: crawlers
  are rare), a file of the same name in the site's `public/` wins (nginx `try_files`). `lastmod` is `PublishedAt`, not
  `UpdatedAt`: saving a draft changes nothing public. Before, both got the admin SPA with status 200.
- **Language routing** (localized site only): `/de` = German home, `/de/about`, `/de/user/profile`; the default
  language's prefix 301s to the unprefixed path (`/en/about` → `/about`), an unknown prefix is a 404, `/de/admin` 301s
  to `/admin`, `/de/home` to `/de`. An unprefixed page/screen/home path with a `cms_lang` cookie naming another
  configured language 302s to that language's path (query kept; admin routes never redirect). Every response carries
  `Vary: Cookie`. The public app's router history base is the prefix (`/de/`), so every router link (menus, footer,
  screens) gets it for free; `src/public/locale.ts` (`localePath`, `stripLocale`) covers the code that builds URLs
  itself (head tags, the shell's fetch, the language switch). The public JSON endpoints take `?lang=`.
- No renderer configured (`Renderer:BaseUrl` empty, e.g. tests) → everything falls back to the shell.
- A page the renderer can't render (500, e.g. an instance block view throws on its data) is skipped and logged: the
  other pages still render, that one is served as the shell, and it's retried on its next change or a new renderer
  build (not by the periodic check, which would otherwise re-render everything every interval).
- **Site meta** (`src/public/head.ts`): document title "{page meta title, else page title} | {firm name}", on home
  without a meta title the firm name alone (rules + h1/og:title: `src/lib/titles.ts`; separator: `site.titleSeparator`,
  a build-time define); description = page meta description, else the first
  paragraph; og:site_name = firm name; og:image = a post's hero, else the first image, else the site's share image (resized, with its size); `<html lang>` = the
  render's language tag (the template carries the default's from `cms()`; `splice` replaces it per render); on a
  localized site canonical = the language's URL, `hreflang` alternates for every language + `x-default` (unprefixed),
  `og:locale` + `og:locale:alternate`.
- Dev: `pnpm dev` server-renders public pages and customer screens itself (`frontend/server/dev-ssr.js`, Vite `ssrLoadModule`), so
  hydration mismatches show up in development; the renderer container isn't needed.

## Newsletter: optional, one due date per subscriber (issue #120)
- **In the CMS instead of a service beside it**: a service needs its own database, backups, login check, mail sending and
  polling for posts. One image for all sites: the tables always exist, `newsletter.enabled` (default off) decides
  whether API (`[NewsletterGate]`, 404), worker, admin tab, block and screens are there.
- **`DueAt`** (indexed, null = nothing to come) is when a subscriber's next mail is due, whatever it is. It's worked out in one SQL
  expression (`NewsletterSql.DueAt`) and nowhere else; emails already received and posts still to announce are uuid
  arrays on the subscriber's row, no row per subscriber and mail.
- **Few queries**: the worker sleeps until the smallest `DueAt` (an hour at most) and is woken by `NewsletterSignal`
  (`Wake` = a row became due, `Changed` = recalculate everybody: emails, settings, post status, restore). A batch of 40 costs
  3 statements however many mails, over one SMTP connection; emails + settings are cached. Budgets: `NewsletterTests`.
- **Saved per batch, after sending**: a hard crash can repeat up to one batch. Saving first would lose mails instead.
- **Posts** are queued inside the publish's transaction, only when never published before (`PublishedTitle` null).
- **Refused vs. down**: a refused recipient pauses that address (12 h; given up after 3 days, if others got mail since). Any
  other SMTP error stops the batch and marks nobody. An email the renderer answers with 500 is that email's fault (a design
  throwing on it): its readers wait an hour, the others go on. Else they would stay first in the queue and block everybody.
- **Order**: confirm emails first (somebody is waiting), then by `DueAt`.
- **Recalculating** writes only rows whose `DueAt` differs: it runs on every change and API start.
- **Rendering**: the renderer turns `NewsletterEmail.vue` into HTML + text (`POST /email`), once per mail and language with a
  placeholder token; the API fills in each recipient's. The admin's editor uses the same component, so its preview
  can't drift. No renderer or SMTP: nothing is sent or marked.
- **Links ask first**: mail scanners open links, so `GET` unsubscribe only leads to the page; the one-click header and the
  page `POST`. Signup answers the same for known and new addresses.
- **Visitors don't pay for it**: form, texts and helpers load only where the form or a link page is shown
  (`NewsletterView.vue` = async wrapper, `locales/newsletter/`, own package entry `@trainpaths/cms/newsletter`).
- **Restore** treats it as ordinary data: the backup's list replaces the current one.

## Localization (issue #45)
Sites need several languages (Swiss clients: de, fr, it + en), in the admin and on the public site. Work plan for the
remaining phases (one PR each): `claude-context/localization/` (README first).
- **Config**: `site.lang` = a tag (one language) or `{ default, localization: [tags] }`. A language's **code** = its
  primary subtag, unique per site: URL prefix, `cms_lang` cookie, message file, key of stored translations (survives
  `de-CH` → `de-DE`). The **tag** goes into `<html lang>`, `hreflang` and `Intl` formats. Validated by the API
  (`CmsConfigLoader`: tags, unique codes, codes not a reserved/configured slug) and `cms()` (`server/site-lang.js`).
- **Languages reach the frontend at build time** (`__CMS_LANGUAGES__`, `src/i18n/languages.ts`) like the palette: the
  public SSR needs them without a request, and `<html lang>` was build-time already. The API still reads the same file
  (routing/rendering), so both read one source.
- **UI strings**: vue-i18n (Composition API), messages per code in `src/locales/public/` (eager: both apps, the server
  render can't wait for a chunk) and `src/locales/admin/` (lazy chunk per language), English = source + fallback;
  the instance's `src/locales/<code>.json` is deep-merged over both. One i18n instance per app (per server render).
  Names that come from config in English (block titles, site config labels) are translated by key unless the config
  renamed them (`i18n/siteConfigLabels.ts`). Pinia stores translate through `translate()`, registered by `createAdmin()`.
- **Admin language** = the `cms_lang` cookie (written by `LanguageDropdown`, not HttpOnly) else the default; switching
  swaps the strings in place. One cookie for admin and public site ("same setting"): no DB column, no API call.
- **Public site** (Phase 2): language prefix with the code, default unprefixed (`/about`, `/de/about`), one
  stored HTML per page and language (`rendered_pages` key `(PageId, Lang)`), `hreflang` alternates; an unprefixed URL
  with a `cms_lang` cookie for another language redirects (see Public pages → Language routing). The public
  `LanguageDropdown` (default footer) remembers the choice and shows the same page under the other language's URL
  without a page load: `entry-client.ts` fetches that language's state (one `/api/public/state` call), renders a fresh
  app under its prefix and swaps it in (`pushState`; back/forward across languages remount too); `<html lang>` + title
  update, the other head tags only on the next load (crawlers get the stored HTML per URL). Missing page → full load.
  Was a full page load: ~1.5 s of unstyled HTML in dev, a white flash and scroll reset in production. Rejected: same URL by cookie/`Accept-Language` (crawlers and
  link previews only ever see one language) and client-side text swapping (wrong language flashes, no SEO, hydration
  mismatches). Storage: a few KB per page and language; a full re-render takes N× longer.
- **Content** (Phase 3): per-field translations on one shared block tree (`translations: { code: { attr } }` per
  block, opt-in `translatable` attributes, page title/meta per language in `pages.Translations` jsonb, published with
  the rest), resolved by the API for public reads (`PublicPageService.Localize`: overlay of non-empty values, else the default;
  `translations` stripped). Layout, images, colours and link URLs stay shared (a link block's site path follows the
  page's language: `localeHref`, like router links); add/move/delete of blocks affects every language.
  Menus and footer links show the translated live title (`PublicPageService.LiveTitle`; `PublicCache` keyed per language; a
  translated title change re-renders other pages like a rename). Editor: `store.editLang` (header select + Page tab
  "Translations" with untranslated + outdated counts); `useBlockAttribute` reads/writes the edited language for translatable
  attributes, `usePageText` for title/meta; the admin preview localizes the working copy client-side
  (`core/localize.ts`, mirror of `Localize`). Saves drop block translations of attributes that aren't `translatable` (`pruneTranslations`): the API
  overlays any stored key publicly, so a stale one would show there while the editor can't.
  Rejected: a block tree per language (layouts drift apart, every image change done N times).
- **Outdated translations**: every translation the editor writes (typing, DeepL) records a hash of the default text
  it was made from (`sourceHash`, FNV-1a, in `translationSources` / page `sources`). A translation whose recorded hash
  differs from the current default text is *outdated*: counted next to the untranslated ones, the block gets an amber
  ring (page fields an amber border), "Translate missing fields" includes them. Editing the translation records the
  current hash again. Rich text is hashed without its formatting (`textSource`: words, line breaks, link targets), since
  every translation has its own; a hash v0.8.0 recorded with the formatting still counts.
  Translations without a hash (written before this existed) count as up to date. The hash, not a
  copy of the old text: it only has to tell "changed", and stays tiny in the jsonb.
- **Machine translation** (Phase 4, optional): with `DEEPL_API_KEY` set, the editor offers "Translate missing fields"
  (and "Re-translate all", behind a confirm) for the edited language: `core/translatable.ts` `textFields` collects the
  default-language text of every untranslated or outdated translatable field (+ title/meta), one `POST /api/translate` (staff,
  ≤500 texts, ≤20 000 chars each (ours, so one always fits a DeepL request; the editor skips a longer paragraph's text and says so, and keeps what came back when a request fails), source = default language), results land in the working copy as one change and one
  undo step (`applyTranslations`). Nothing is saved or published by itself: the owner reviews, saves, publishes.
  `ITranslator` seam → `DeepLTranslator` (free keys `:fx` → api-free.deepl.com; batches of ≤ 50 texts and ≤ 120 KB as escaped JSON, 3 in parallel; `EN-US`/`EN-GB`,
  `PT-PT`/`PT-BR` targets; no Swiss German at DeepL → `ß` replaced by `ss` for `de-CH`; empty texts never sent).
  **Privacy**: page text leaves the server to DeepL. The Pro API doesn't keep texts; the free API may use them to
  improve its models. Site owners must know before a key is set. Cost = characters translated (only missing fields by
  default).
- nb-ui has no message hook: its built-in texts are English (`UnsavedChangesDialog` → our `components/UnsavedDialog.vue`;
  aria-labels like "Close" stay English) and its `Popover` touches `document` in setup, so `LanguageDropdown` server-renders
  only its trigger.

## Limits
- Global request body cap is 64 KB (Kestrel). Page writes raise it to **2 MB** via
  `[RequestSizeLimit]`; nginx has a matching `location /api/pages { client_max_body_size 2m; }`.
- Media uploads: 10 MB (`MediaController` `[RequestSizeLimit]` + form limit); nginx `location = /api/media` allows 11m.
- Rate limiting: page and media endpoints use policy `pages` (600/min per IP) — the editor and its
  media picker send more than the `auth` policy (120/min) allows.

## Editor state & saving
- Pinia store `useEditorStore` (`frontend/src/stores/editor.ts`) holds the page's `blocks` tree.
- Undo/redo (`stores/editorHistory.ts`): snapshot history (max 50) of the blocks and the page settings saved with them (title, meta, translations, hero,
  page fields); every mutation pushes a snapshot. What is typed into a title/meta field from focus to focus is one step.
  Not in the history: tags and slug (saved on their own and live right away: undoing one would change the public site),
  publish/unpublish, a media item's alt text.
- Autosave 2 s after the last change (`AUTOSAVE_DELAY`), only when something differs from the saved copy; leaving a field
  saves nothing, undo/redo neither (they only restart a wait that runs). A failed one shows its error (gone with the next save
  that works) and isn't repeated by itself. Any save ends the wait, so
  a state is sent once. Closing the tab with unsaved changes asks first (`beforeunload`). Saves are **serialized** (a save requested mid-flight re-runs after) so an
  older snapshot can't overwrite a newer one. **Leaving the editor saves first** (route guard in `Editor.vue`: Back, links,
  browser history); when that fails (no title, server unreachable) it asks (`UnsavedDialog`) and never drops edits by itself. The draft
  preview shows the saved copy, so its button saves first too. Saves only write the working
  copy (Draft vs live). Dirty tracking: `isDirty` = the content (title, meta, translations, blocks) differs from the last saved JSON
  (undo back to it = clean); Save is disabled when clean and `savePage` skips clean pages. `publish()`/`unpublish()`
  send `{status}` alone, after any save in flight; the rules for the buttons (header + Page tab) live in one composable
  (`lib/web-editor/composables/usePublishState.ts`).
- `PUT /api/pages/{id}` is the only page write besides create/import/duplicate/delete: a partial update of title, slug,
  meta, blocks, `status` and `tags` (omitted fields untouched), validated as a whole before anything changes, one
  transaction. It answers with the slim `PageSummary` (no 2 MB blocks echo); the pages store merges it plus what was
  sent into its cached detail (`applySaved`). Tags alone don't bump `UpdatedAt`; they render nothing, except on a published post
  (post lists show them).
- The shell (no stored HTML yet) loads page + main menu + site config in one `GET /api/public/state/{slug}`; dev SSR
  uses the same call.

## Styling
- Tailwind v4, tokens in `@theme` in `frontend/src/style.css`; spacing unit = 1px (`p-16` = 16px).
- The web-editor look is the app-wide theme (primary `#1a73e8`, gray borders, white surfaces, system font).
- `style.css` restores three Tailwind v3 defaults the ported editor relies on (gray-200 border colour,
  gray-400 placeholders, pointer cursor on buttons).
- Exceptions to the "Tailwind only" rule: `@apply` component classes in `lib/web-editor/web-editor.css` and
  SFC `<style>` blocks (with `@reference`), and inline `:style` for **user-chosen block colours** (arbitrary
  hex values can't be Tailwind classes).

## Why not Nuxt anymore
The CMS already has a Vue SPA + .NET API; Nuxt's server routes were the editor's only backend. Porting
meant: explicit imports instead of auto-imports, `RouterLink` for `NuxtLink`, the hey-api client instead of
`$fetch`, and `registerAllBlocks()` (now called by the editor itself) instead of a Nuxt plugin. Public pages
later got server rendering without Nuxt (see Public pages).
