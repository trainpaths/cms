# CLAUDE.md — CMS

A block-based CMS: website owners (staff accounts) build pages in a block editor;
published pages are public at `/{slug}`. Built on the vue-csapi-template (Vue 3 SPA + C# .NET 11 API +
PostgreSQL, Customer + Staff JWT auth). The block editor was ported from the standalone
`gutenberg-copy` (NuxtBlocks) project.

**This repo is the framework.** Client sites are separate *instance* repos that import it (like nb-ui):
the frontend as the source package `@trainpaths/cms` (`frontend/`), the API as a prebuilt image. An instance
adds its own blocks, templates, overrides, theme and `cms.config.json`; `playground/` is the in-repo instance used
for development and e2e. Why/how: `claude-context/ARCHITECTURE.md` → Framework and instances. Split tracked in issue #63.

## Context docs (read before implementing)
`claude-context/` holds the design docs — read the relevant one first:
1. **`PROJECT_OVERVIEW.md`** — what the CMS is, who uses it, feature map, roadmap/open items
2. **`ARCHITECTURE.md`** — key decisions (Postgres jsonb instead of Mongo, auth model, slugs, limits) and why
3. **`BLOCK_SYSTEM.md`** — block data model, registry, editor/view split, **how to add a new block type**
4. **`localization/`** — languages: state after Phase 1 + handoff plans for Phases 2–4 (`README.md` first)

`frontend/docs/INSTANCE_GUIDE.md` is the guide for **instance developers** (ships in the package): keep it current
whenever config keys, extension points, stable override points, exports or the Docker setup change.

Per-directory quick references (keep them current when you change those areas):
```
frontend/CLAUDE.md                    the @trainpaths/cms package: entries, vite plugin, routes, stores, nb-ui, theme
frontend/src/lib/web-editor/CLAUDE.md  block editor library (the biggest part of the frontend)
playground/CLAUDE.md                  dev instance app + e2e suite
api-backend/CLAUDE.md                 .NET API: auth, pages, config, tests, OpenAPI generation
```

## Tech stack
| Layer      | Tech |
|------------|------|
| Frontend   | Vue 3 (`<script setup>`), TypeScript, Vite, vue-router, Pinia, Tailwind v4 (1 spacing unit = 1px) |
| UI kit     | `@trainpaths/nb-ui` (own public repo, installed from a git tag; re-exported as `@trainpaths/cms/ui`) |
| API client | hey-api, generated from the committed `frontend/openapi/swagger.json` into the committed `frontend/src/api/` |
| Backend    | C# .NET 11 controllers, EF Core 11 + Npgsql, JWT bearer |
| Database   | PostgreSQL 19 (auth tables, `pages` with the block tree in a `jsonb` column, `tags`/`page_tags`, `menus` (jsonb item tree), `media_assets`, `site_config`, `backup_settings`) |
| Backups    | API runs `pg_dump`/`pg_restore`/`psql` (client 19 in the api image): DB + media archives in `/backups` (`BACKUP_DIR`), see ARCHITECTURE.md → Backups |
| Media      | SeaweedFS (S3 API, internal only); the API streams files at `/api/public/media/{key}` |
| Serving    | nginx (frontend container): admin SPA, `/api` reverse proxy, public pages via the API's stored HTML |
| Public SSR | `renderer` container (Node, `frontend/server/render-server.js`): Vue SSR of public pages on content change; see ARCHITECTURE.md → Public pages |

## Layout
```
claude-context/          design docs (see above)
frontend/                @trainpaths/cms package (raw source): admin SPA, public site, editor, built-in blocks,
                         vite plugin, server/ (renderer, dev SSR), nginx.conf, generated API client
  src/lib/web-editor/     block editor library (editor, blocks, view renderer, limits)
playground/              instance app on `workspace:*` (cms.config.json, index.html, public.html, entry stubs, style.css,
                         sample block/override/template) + e2e/ + demo/ (browser-only demo for GitHub Pages, see playground/CLAUDE.md)
api-backend/             .NET API (+ Tests/: xUnit unit + Testcontainers integration)
package.json, pnpm-workspace.yaml   pnpm workspace root (frontend + playground; ESLint, all repo scripts)
Dockerfile               5-stage build: api-build → frontend-build (playground) → api → renderer → frontend
compose.yaml             postgres + seaweedfs (internal `backend` network) + api + renderer + frontend (the playground
                         instance); ports on 127.0.0.1 only; `backups-init` chowns the backups bind mount, `db-init` sets up the api's database role; all
                         services no-new-privileges + cap_drop ALL (ARCHITECTURE.md → Networking)
.env.example             copy to .env (git-ignored)
```

## Commands
```bash
cp .env.example .env     # set API_JWT_KEY + TWO_FACTOR_KEY + DB_APP_PASSWORD + S3_SECRET_KEY (openssl rand -hex 32) + BOOTSTRAP_SUPERADMIN_* (first staff login)
pnpm install             # workspace
pnpm docker:up           # full stack (playground) → http://localhost:5173; docker:down stops
pnpm dev                 # postgres + seaweedfs + api in docker, playground Vite dev server with hot reload
                         # (dev:build rebuilds the api image first; dev:web = Vite only)
pnpm build:back          # dotnet build → regenerates frontend/openapi/swagger.json (commit it; CI checks drift)
pnpm gen-api             # regenerate the typed client frontend/src/api/ from swagger.json (commit it; CI checks drift)
pnpm lint                # ESLint (package + playground)
pnpm format              # Prettier: run before every commit (CI: format:check)
pnpm typecheck           # vue-tsc: package + playground
pnpm build:front         # playground type-check + build (client + SSR bundles)
pnpm test:back           # xUnit (needs Docker for Testcontainers)
pnpm test:front          # Vitest unit tests (SSR render)
pnpm test:e2e            # Playwright (needs the stack running; editor specs need staff creds, see frontend/CLAUDE.md)
pnpm test:all            # test:back + test:front + test:e2e
pnpm dev:demo            # browser-only demo (playground/demo/, no Docker) → http://localhost:5173
pnpm build:demo          # demo → playground/dist-demo/ (what pages.yml deploys); test:demo = its Vitest
```

**No local .NET SDK?** Run `dotnet` in the SDK image with the repo mounted at the same path (the
Testcontainers tests also need the Docker socket):
```bash
docker run --rm --network host -v "$PWD":"$PWD" -w "$PWD" \
  -v /var/run/docker.sock:/var/run/docker.sock --group-add "$(stat -c %g /var/run/docker.sock)" \
  --user "$(id -u):$(id -g)" -e HOME=/tmp/dnhome -e DOTNET_CLI_HOME=/tmp/dnhome \
  mcr.microsoft.com/dotnet/sdk:11.0 dotnet test --project api-backend/Tests/Tests.csproj
```
(`dotnet ef` needs `dotnet tool install --global dotnet-ef --version 11.0.1` inside the container first.)
In the container `dotnet test` can hang after the last test (build servers keep it open). Then build with
`-e MSBUILDDISABLENODEREUSE=1 … dotnet build api-backend/Tests/Tests.csproj -p:UseSharedCompilation=false` and run
`api-backend/Tests/bin/Debug/net11.0/api-backend.Tests` in the same image (whole suite: ~40 s).
`BackupRoundTripTests` need `pg_dump`/`pg_restore`/`psql` 19 and are skipped without them (the plain SDK image has
none; CI installs them): build an SDK image with `postgresql-client-19` (same apt lines as the Dockerfile's `api`
stage) and run the command above with it.

## .env vars
`.env` is read by docker compose (`${VAR}` interpolation) and Vite (`loadEnv`). Host-side
`dotnet run` does **not** read it; it uses `appsettings*.json`. Postgres and SeaweedFS are not exposed to the host and
sit on the internal `backend` network (only the api joins both). Production: a reverse proxy on the host → `127.0.0.1:FRONTEND_PORT`
(nginx trusts its X-Forwarded-For, see ARCHITECTURE.md → Networking).
```
API_PORT=5183 / FRONTEND_PORT=5173     host ports (bound to 127.0.0.1; API_PORT only matters for `pnpm dev`)
DB_NAME, DB_USER, DB_PASSWORD          postgres (superuser: only the db-init service uses it)
DB_APP_USER, DB_APP_PASSWORD (required)  the api's own role, created by db-init → ConnectionStrings:Postgres
ASPNETCORE_ENVIRONMENT                 Production (default) | Development
CORS_ORIGINS                           → Cors:Origins
API_JWT_KEY (required, ≥32 chars), API_JWT_ISSUER/AUDIENCE/ACCESS_MINUTES/REFRESH_DAYS  → Jwt:*
TWO_FACTOR_KEY (required, ≥32 chars)   → TwoFactor:Key (encrypts the admins' 2FA secrets; a new one = everyone sets 2FA up again)
RATE_LIMIT_PERMIT/WINDOW_SECONDS/QUEUE           → RateLimiting:*          (credential endpoints)
RATE_LIMIT_GENERAL_PERMIT/WINDOW_SECONDS         → RateLimiting:General:*  (session endpoints)
RATE_LIMIT_PAGES_PERMIT/WINDOW_SECONDS           → RateLimiting:Pages:*    (editor + public pages, 600/min)
FORWARDED_KNOWN_NETWORKS               → ForwardedHeaders:KnownNetworks
AUTH_SECURE_COOKIE                     → Auth:SecureCookie
BOOTSTRAP_SUPERADMIN_EMAIL/PASSWORD    first staff account (= site owner who can use the editor)
S3_ACCESS_KEY/S3_SECRET_KEY (required), S3_BUCKET   SeaweedFS admin identity → Storage:S3:* (endpoint fixed: http://seaweedfs:8333)
BACKUP_DIR                             host folder for backup archives (→ /backups in the api; empty = ./backups)
SMTP_*, EMAIL_FROM, EMAIL_FROM_NAME, APP_BASE_URL   email (empty SMTP_HOST → console sender); APP_BASE_URL is also
                                       the public origin in canonical/OG tags (→ Renderer:PublicBaseUrl)
DEEPL_API_KEY                          editor "Translate missing fields" (→ Translation:DeepL:ApiKey; empty = off; page
                                       text is sent to DeepL, see ARCHITECTURE.md → Localization)
VITE_API_BASE_URL                      Vite dev proxy target only (http://127.0.0.1:API_PORT; the port is IPv4-only)
```

## Data flow
Browser → nginx (or Vite in dev) → `/api/*` → .NET API → PostgreSQL (+ SeaweedFS for media bytes).
Public pages: nginx → API `/api/public/html/{slug}` → HTML pre-rendered by the `renderer` (Vite dev renders them itself).
Typed client generated from the committed contract (and committed itself: instances don't run hey-api); EF migrations auto-apply on API startup
(skipped during build-time OpenAPI generation, detected via the `GetDocument.Insider` host).

## Code style
- **Indentation: tabs everywhere** (`.editorconfig`; YAML uses spaces). EF-generated `Migrations/` keep their spaces.
- **C#**: Multi-line initializers, collection expressions, enums, anonymous
  objects, switch expressions: trailing comma on the last item, closing bracket on its own line.
  Parameter/argument lists (records, primary ctors, calls) can't take a trailing comma, so their `)`
  stays on the last item's line.
- **Frontend**: Prettier decides the formatting (`.prettierrc`; `pnpm format`, checked in CI; not C#, Markdown, YAML and
  HTML: `.prettierignore`), ESLint the rest (`pnpm lint`).

## CI + releases (.github/workflows/)
`ci.yml` runs on PRs into `dev` and `main` + pushes to `main`. **backend**: vulnerable-package check, `dotnet test`,
OpenAPI drift check. **frontend**: `pnpm audit`, generated-client drift check, lint, Prettier check, typecheck, Vitest, compose stack,
Playwright from `playground/` (with a bootstrap super admin for the editor specs), plus `test:demo` + `build:demo`.
Dependabot opens weekly update PRs into `dev` (its config is read from `main`). `pages.yml`: push to `main` → `build:demo` → GitHub Pages
(https://trainpaths.github.io/cms/; repo Settings → Pages → Source "GitHub Actions").
The backend job installs `postgresql-client-19` (backup round-trip tests).
`release.yml` runs after a green CI run on `main` (or manually, forcing the bump): Conventional Commits since the last
tag → bump (only docs/chore/ci/test/style/build → none). **Pre-1.0 (now)**: `!`/`BREAKING CHANGE` → minor, everything
else → patch; 1.0.0 only by a manual run with `major` (the user decides when). From 1.x: `!` major, `feat` minor, else
patch. No tag at all → the first release is v0.0.1. Commits
`chore(release): vX.Y.Z` (version in `frontend/package.json`) **on the tag only**, GitHub release, pushes
`ghcr.io/trainpaths/cms-api:X.Y.Z` / `:X.Y` / `:latest` (amd64 + arm64; build arg `CMS_VERSION` → `Cms:Version`, recorded in
backup manifests). `main` is protected (PR + required checks)
and never gets the release commit: its `frontend/package.json` version is stale, tags are authoritative.
**Breaking for instances** (config keys, override points, block contract, entry stubs) → mark the commit `!`.

## Git workflow
- **`dev`** = integration branch, **`main`** = released state (default branch on GitHub). Every green push to `main` may release
  (see above), so it only changes through a release PR. Client sites deploy from their own instance repos
  (`trainpaths/cms-starter` template).
- **Before starting any work, sync with remote**: `git fetch origin --prune && git checkout dev && git pull`,
  then branch from the fresh `dev`. Local refs are often stale (the user merges/pushes from elsewhere).
- **Work**: feature branches off `dev` (`feat/...`, `fix/...`) → PR into `dev` → rebase-merge (`gh pr merge --rebase`, only when
  the user says so) → delete branch. The release reads each rebased commit, so keep them Conventional. Name the issue in
  the PR body (`For #N`): GitHub closes issues only from the default branch, the release PR does it.
- **Release, only when the user asks for it**: one PR `dev` → `main`, titled `Release vX.Y.Z` (the version `release.yml` will pick).
  The body lists everything since the last release (`git log --no-merges origin/main..origin/dev`) in plain words, grouped
  into features, fixes, dependencies/internal; what to do when upgrading an instance first; a `Closes #N` line per
  finished issue. More work lands on `dev` while it's open → update the list.
- **Merge the release PR with a merge commit** (`gh pr merge --merge`, only when the user says so), never rebase or squash: those
  write the commits again under new hashes, `dev` and `main` drift apart and the next release PR conflicts. Never delete
  `dev`. Nothing to sync back afterwards.
- **Urgent fix**: the same way (PR into `dev`, then a release PR). `dev` holds something that can't go out yet → branch off
  `main`, PR into `main`, then merge `main` into `dev`.
- **Stacked PRs** (only when B really needs A's unmerged code, e.g. a migration on top of A's schema; independent work
  branches off `dev`): branch B off A, PR B into `dev` too (CI only runs for PRs into `dev` and `main`), say "merge #A first"
  in B's body. A's rebase-merge rewrites its commits, so afterwards B conflicts with `dev`. Then move only B's own
  commits: `git fetch origin && git rebase --onto origin/dev <A's old tip> <B>` (old tip = A's last commit as it is in
  B's history; `git diff <A's old tip> origin/dev` empty = A landed unchanged), check `git log origin/dev..B` lists only
  B's commits, `git push --force-with-lease`, update B's body.
- Work is tracked in GitHub issues (plan as a checkbox list; tick items off; close when done).

**Conventional Commits**, short single line: `<type>(<scope>): <description>`
- Types: `feat`, `fix`, `refactor`, `style`, `docs`, `test`, `chore`
- Scopes: `editor`, `blocks`, `ui`, `store`, `api`, `auth`, `db`, `infra`, `dep`
