# Project Overview — CMS

## What this is
A content management system where **website owners** build pages from blocks and **anyone** can read
the published result. The editor is a recreation of WordPress Gutenberg's *block logic* (not WordPress
compatible, not its UI code): everything is a block, blocks nest, block types are registered with a
schema, and the whole page is one JSON tree.

It's a **framework**: each client site is its own instance repo that imports this one (frontend package + API
image) and adds blocks, overrides, theme and config (`ARCHITECTURE.md` → Framework and instances).

It grew out of two projects:
- `vue-csapi-template` — Vue 3 + .NET 10 + Postgres starter with Customer/Staff JWT auth (this repo's base)
- `gutenberg-copy` (NuxtBlocks) — a standalone Nuxt 4 + MongoDB block editor, ported here to plain Vue
  (`frontend/src/lib/web-editor/`) with its API moved into the .NET backend and its storage into Postgres

## Who uses it
| Role | Account | Can |
|------|---------|-----|
| Site owner | **Staff** (first one bootstrapped from `BOOTSTRAP_SUPERADMIN_*`; super admins manage the others under Profile → Users) | log in, create/edit/delete pages, publish/unpublish (saving never publishes: visitors see the last published version) |
| Visitor | none | read published pages at `/{slug}` |
| Customer | Customer (self-registration, only with `publicAuth` in the instance config) | currently nothing CMS-specific — kept from the template for future member features |

## Feature map
| Feature | Where |
|---------|-------|
| Staff login, sessions, password flows | template auth (`api-backend/Controllers/*AuthController.cs`, `frontend/src/stores/auth.ts`) |
| Two-factor login for every staff account (authenticator app, recovery codes), fresh code for critical actions | `api-backend/Services/Auth/TwoFactor/`, `frontend/src/components/two-factor/` |
| User management (Profile → Users: super admins create, edit, block, delete admins and set temporary passwords, changed at the first login; with `publicAuth` every admin searches and blocks customer logins) | `frontend/src/components/users/`; API `StaffUsersController.cs`, `CustomersController.cs`, `Services/Auth/UserAdminService.cs` |
| Page list / create / view / delete | `/admin/pages` → `frontend/src/views/admin/Pages.vue` |
| Posts (pages of kind post: fixed layout with hero image, text blocks, tags as categories; post lists from the public state, built-in `posts` block; external posts = a card with a link, no page, edited in a modal) | `/admin/posts` (same list view), editor post mode (`editor/PostHeroEdit.vue`), public `views/PostContent.vue`, `stores/posts.ts`, `lib/posts.ts`; API `GET /api/public/posts`, `PublicPageService.GetPublishedPostsAsync`; ARCHITECTURE.md → Posts |
| Newsletter (optional, `newsletter` in the instance config: signup block, email series, email per new post, subscribers) | `/admin/newsletter` → `frontend/src/views/admin/Newsletter.vue`; emails `frontend/src/newsletter/`, `components/NewsletterEmail.vue`; API `api-backend/Services/Newsletter/`; ARCHITECTURE.md → Newsletter |
| Admin navigation (left sidebar; full-screen burger menu on phones) + admin bar above the public site for staff | `frontend/src/components/AppNav.vue`, `components/AdminBar.vue` |
| Instance config (`cms.config.json`: public auth, site language(s), hidden blocks, theme colour palette (block text/background colours; applied by `cms()` at build time), seeded pages incl. locked/template pages) | `api-backend/Services/Cms/`, `/api/public/instance`, schema `frontend/cms.config.schema.json` |
| Localization (`site.lang`: one or several languages; UI strings in en/de/fr/it via vue-i18n, instance `src/locales/` overrides; admin language from the `cms_lang` cookie, `LanguageDropdown`; public pages per language at `/de/about`, rendered per language, `hreflang`, switch in the footer; translated page content (title, meta, `translatable` block attributes on one shared tree, edited per language in the editor)). optional DeepL pre-fill of missing translations (`DEEPL_API_KEY`) | `frontend/src/i18n/`, `frontend/src/locales/`, `components/LanguageDropdown.vue`, `frontend/src/public/locale.ts` |
| Config pages (default: Home, Privacy Policy, Legal; seeded on a fresh install, locked/template ones on every start) | `api-backend/Services/Pages/PageSeeder.cs`, `Services/Cms/DefaultPages.cs` |
| Template pages (instance `src/templates/<name>.vue` renders the page; slug fixed, undeletable) | `frontend/src/public/templates.ts`, `views/PageView.vue` |
| Block editor (3-panel: Blocks/Outline tabs, canvas, settings; desktop: mobile view toggle = canvas at 390px) | `/admin/pages/:id` → `lib/web-editor/editor/Editor.vue` |
| Draft preview (the saved working copy) | `/admin/pages/:id/preview` |
| Save vs publish (draft/live snapshot, header Save / Publish / Publish changes / Unpublish) | ARCHITECTURE.md → Draft vs live; `stores/editor.ts`, `composables/usePublishState.ts` |
| Page settings (slug, meta title/description, tags, publish) | right sidebar when no block is selected (`editor/PageSettings.vue`) |
| Sitemap + robots.txt | API `SitemapController`, served at the site root by nginx (see ARCHITECTURE.md → Public pages) |
| Public page rendering | Server-rendered on content change, hydrated: `frontend/src/public/` (Vue SSR) via the `renderer` service; API `RenderWorker` + `PublicHtmlController` (see ARCHITECTURE.md → Public pages) |
| Pages API | `api-backend/Controllers/PagesController.cs` (staff), `PublicPagesController.cs` (anonymous) |
| Media library (upload, rename, alt text, delete; resized WebP versions made by the API) | `/admin/media` → `views/admin/Media.vue`; in the editor: Upload / Choose existing on image + card blocks |
| Site config ("Configuration": fixed fields + groups shaped by the instance config, e.g. firm name, contact, socials; logo, icon) | `/admin/configuration` → `views/admin/Configuration.vue` (+ `components/config/`); public footer `components/SiteFooter.vue` (firm + contact + footer pages + socials), public favicon |
| Site config API | `SiteConfigController.cs` (staff GET/PUT), `PublicSiteConfigController.cs` (anonymous GET) |
| Full backups (super admins; Profile → Backups tab, summary card on the dashboard): DB + media archives, daily/weekly/biweekly/monthly schedule + retention, everything deleted after 2 years, back up now, download, upload, restore (pre-restore backup first, signs everyone out) | `api-backend/Services/Backup/`, `/api/backups`, `components/backups/BackupsPanel.vue` + `BackupsSummary.vue`; design ARCHITECTURE.md → Backups |
| Page JSON export/import (Export in a page row's "…" menu + editor Export section; Duplicate in the same menu = import of a copy; "Import" in the "+ New Page" row creates a new draft, slug deduplicated, media by id: unknown ids reported) | `frontend/src/lib/pageExport.ts`, `views/admin/Pages.vue`; API `POST /api/pages/import` |
| Page tags (editor Page tab, pages-list modal; autocomplete + 3 most popular) + page search / tag filter / status checkboxes (pages + posts list; posts also External) / updatedAt sort | nb-ui `TagInput`, `components/PageFilters.vue`; API `PUT /api/pages/{id}` (`tags`), `GET /api/tags` |
| Menus (nested links/folders; fixed **main** menu = public navigation, extra menus e.g. for a footer) | `/admin/menus` → `views/admin/Menus.vue`; public `components/SiteHeader.vue`; API `MenusController.cs`, `PublicMenusController.cs` |
| Media API + storage | `MediaController.cs` (staff), `PublicMediaController.cs` (anonymous file reads) → SeaweedFS (S3) |

Block types today: **card** (container, accepts link), **heading**, **paragraph**, **image** (from the media library),
**list** (accepts list-item), **list-item**, **link**, **posts** (cards of the published posts, by tags),
**newsletter** (signup form, only with the newsletter on).

## Roadmap / open items
- **Media follow-ups** — usage tracking ("used on N pages", block delete when in use), focal point / cropping,
  non-image files. External image URLs are not supported (CSP `img-src 'self'`).
- **Customers** — no CMS role yet; decide if they become members/commenters or get removed.
- **Page hierarchy** — not started. SEO: per-page meta title/description exist (PageSettings); no per-page OG image
  (first image, else the site's share image) or noindex yet. Menus + public main nav exist; a footer menu would render another
  handle the same way (`usePublicMenusStore().load('<handle>')`).
- **Site config follow-ups** — SVG logos/icons (needs sanitizing), using config fields inside blocks, own titles per language.
- **Concurrent editing** — last write wins (no optimistic concurrency yet).
