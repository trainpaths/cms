# lib/web-editor — block editor library

Block editor, ported from the Nuxt project `gutenberg-copy` to plain Vue.
Concepts, contract and "add a block" checklist: `claude-context/BLOCK_SYSTEM.md` (repo root).

**Import from the barrel** (`index.ts`) in app code: `WebEditor`, `ViewBlockList`,
`registerAllBlocks`, `useEditorStore`, `useMediaStore`, `MediaGrid`, `MediaUploadButton`, `ApiError`,
`errorMessage`, limits, types. API calls go straight to the generated SDK (`src/api/sdk.gen`). Inside the library use
relative imports; there are no auto-imports (every `ref`/`computed`/component is imported explicitly).

## Files

```
index.ts            public API (barrel)
limits.ts           client-side mirrors of API validation (MEDIA_ACCEPT/MAX_BYTES/ALT_MAX/FILENAME_MAX, CONFIG_*,
                    TAG_* + normalizeTag, MENU_* + normalizeHandle)
core/types.ts       BlockInstance, BlockType (edit side; views are in core/blockViews.ts), BlockContext; page/media/config types
                    re-exported from the generated client (BlockInstance is structurally the API's Block)
core/blockRegistry.ts   Map registry + createBlockInstance (nanoid ids, attribute defaults)
core/blockTypes.ts  registerAllBlocks(): globs blocks/*/index.ts + the instance app's /src/blocks/*/index.ts (after the
                    built-ins: same name replaces); inserter order = registration order (built-ins alphabetical by folder, then app
                    blocks; a replacing block keeps the built-in's place) (idempotent; called by
                    editor/Editor.vue). No `view` field
core/blockViews.ts  getBlockView(name): globs blocks/*/*View.vue + /src/blocks/*/*View.vue (named via block.json); public
                    site + preview. Separate so the public site has no editor code
core/nesting.ts     findBlock(id, list) (block + the list it sits in), canNest(name, parentName): the one rule for what goes where (`parent` + `allowedBlocks`; inserters, sidebar,
                    drag & drop); hasDescendant
core/defineBlock.ts defineBlock(meta, definition): block.json + editor definition → BlockType
core/colors.ts      block colours: `themeColors` (palette from `__CMS_THEME_COLORS__`, defined by cms(); {} in Vitest),
                    paletteFor(supports.backgroundColor|textColor: true = all, key list = those in order, missing keys
                    skipped + dev warning once), colorValue (key → var(--color-key), legacy hex as is, else none),
                    blockColorStyle (both wrappers)
core/translatable.ts  isTranslatable(blockName, key) (`translatable: true` in the block type), textFields(blocks, page,
                    translations, missingIn?) = translatable fields with a default value (page title/meta first), only
                    the untranslated ones of a language with `missingIn` (+ outdated with `withOutdated`: DeepL pre-fill),
                    sourceHash (FNV-1a of a default text, recorded per translation), blockFieldState / pageFieldState
                    (missing | outdated | ok), blockOutdated (BlockWrapper amber ring), translationCounts ({missing,
                    outdated} per language in one walk: store.translationStatus), pruneTranslations (drops
                    non-translatable keys + sources without a translation; what a save sends)
core/links.ts       safeHref: link attributes rendered as `href` (only http(s), mailto, tel, paths, anchors)
core/richText.ts    rich text (typed Tiptap JSON, rules = the API's Services/Pages/RichText.cs): cleanRichText
                    (canonical form, null when empty: compare only cleaned ones), toRichText (attribute value → document; converts
                    old plain strings), isRichText, textOf (one line of plain text), textSource (what translation hashes are
                    of: a string as is, richTextSource of a document), cleanBlocks (documents in canonical key order: page
                    load), firstParagraph, isRichTextLink / toRichTextLink. No Tiptap import: used by the public site
core/localize.ts    localizeBlocks / localizeText: mirror of the API's PublicPageService.Localize (admin preview)
blocks/<name>/      block.json (name, title, category, description, supports, parent?) + index.ts (`export default defineBlock(meta, {icon,
                    attributes, edit, settings?})`) + <Name>Edit/View/Icon.vue [+ <Name>Settings.vue]. Picked up
                    automatically: no central list (card, heading, paragraph (= "Text", rich text), image, list, list-item, link, posts:
                    cards from `stores/posts.ts`, shared `PostsList.vue`,
                    newsletter: signup form, offered only with the newsletter on)
editor/Editor.vue   editor for ONE page: props pageId/publicBase/previewPath, emits back; loads the page
                    (cached copy from usePagesStore first, then the server copy),
                    route guard: saves before leaving, UnsavedDialog when that fails; closePage on unmount;
                    hosts the error toast
editor/EditorHeader.vue   back (stays on phones: the only visible way out), left-sidebar toggle, title (in the edited
                    language, usePageText; hidden < sm → PageSettings shows it; `field-sizing-content`), EditLanguageSelect right after it
                    (localized sites, md+: `components/LanguagePicker.vue` like the site switch, store.editLang +
                    untranslated/outdated count badges), right group: undo/redo, mobile view toggle (phone icon, md+ only:
                    `max-md:hidden!`, the unlayered `.header-icon-btn` would beat the plain utility), View/Preview link (`eye` icon, like the pages list; Preview
                    saves unsaved changes first, not opened when that fails), Save
                    (disabled when clean / saving), Publish ("Publish" / "Publish changes" text button md+, `globe` square
                    button < md, both primary outline; rules, tooltip + confirm from usePublishState), Unpublish (bordered `globe-slash`, only
                    when published; text lg+, icon only sm–lg, hidden < sm: Page tab has it),
                    right-sidebar toggle; toggles show open state by colour (`.header-icon-btn--active`, `aria-pressed`)
editor/EditorLayout.vue   md+: flex row, left LeftSidebar | scrolling <main> (flex-1, min-w-320, `@container/canvas`) | right
                          settings; widths left 240, right 240 (lg 280) (slot + inner panel carry the same classes);
                          canvas takes what the open sidebars leave. Below 320px of canvas the aside slots
                          shrink (min-w-0) and their absolute panels overlap the canvas (z-30). < md: sidebars are fixed
                          full-screen modals under the header, `#editor-mobile-toolbar` sticky bar at the top of
                          <main> (v-show while a block is selected). Canvas column is `@container` (blocks size by it) and
                          grows (flex) so the root BlockList fills it (drop below last block = append).
                          Its width: the core max-w-3xl column, or with the instance's `editor.canvasWidth` the full
                          canvas, laid out ≥ that width and CSS `zoom`ed to fit (ResizeObserver on `main`; phones unzoomed). The blocks in it
                          get the public page's column (`editor-block-column`): PageColumnProbe.vue renders the page's real layout
                          (PageView: template / post / page, overrides included) invisibly with one stand-in block and
                          measures it, so nothing repeats the site's max widths
                          Mobile view (store.mobileView, desktop only): column 390px in a white frame on grey, unzoomed;
                          the frame is then `@container/canvas` instead of `main` (no wide/full overhang)
                          Sidebars open/close with a `<Transition>`: slot width from 0 (md+, `md:w-0!`) + panel
                          (`*:` child) slides from its edge; container `overflow-x-clip`; off under motion-reduce
editor/PostHeroEdit.vue   post mode (store.pageKind 'post'): hero image above the text, store.setHeroMedia; inserters offer
                          `store.offers(name)` = instance choice + POST_BLOCKS only in a post
editor/richText/          everything that imports Tiptap (3, core only: no `@tiptap/vue-3`), **load it lazily only**:
                          extensions.ts (the schema = the API's node/mark list; cleanPastedHtml: pasted h1 → heading 1 = h2,
                          Google Docs wrapper), html.ts (toHtmlParts / fromHtmlParts: one HTML string per paragraph for DeepL),
                          RichTextField.vue (the text; emits cleaned documents + the editor (`ready`)), RichTextToolbar.vue (align,
                          style, bold/italic/underline, link row, divider for one editor), RichTextEditor.vue (both,
                          toolbar on top: newsletter emails), index.ts (what blocks load: field + toolbar)
editor/RichTextAttribute.vue  a block's `richText` attribute on the canvas: static text until the editor is there
                          (loadRichText.ts: one shared chunk), field in store.editLang, toolbar in the block's toolbar while
                          selected, focus → blur = one block history step. Exported for instance blocks
editor/BlockList.vue      recursive list + HTML5 drag/drop (move + create from sidebar, validity via
                          useBlockDrag; handlers stopPropagation so the innermost list decides); Inserter for nested lists.
                          Drop index from pointer vs block midpoints (upper half = before). Indicator slots (h-10) always
                          rendered; active line (bg-primary) grows 0 → 4px, 3px space each side: no layout shift. Root list with no blocks renders the
                          "Start adding blocks" placeholder, which is the drop target for the first block
editor/BlockWrapper.vue   selection/hover ring (no padding/border: blocks pad themselves), data-block-id, floating toolbar (grip = only drag source), #inline-toolbar-{id}
                          target, width/colours; toolbar, left to right: grip, icon (title = tooltip only), the block's
                          inline toolbar, ↑ ↓ duplicate remove at the far right (compact, gap-2; divider while
                          there are block controls); right edge at 70% of the block's width, moved to stay on the canvas
                          (useToolbarPosition); no overflow-hidden (would clip child toolbars). Mobile: toolbar
                          `<Teleport :disabled>` into `#editor-mobile-toolbar` when selected, no hover toolbars.
                          wide/full overhang only when `main` has room (`@min-[784px]/canvas`, `@min-[816px]/canvas`;
                          ViewBlockWrapper uses the same widths as viewport variants)
editor/InlineToolbar.vue  <Teleport defer> into the wrapper toolbar (defer: target isn't attached yet on insert)
editor/Inserter.vue       inline "+ Block" buttons filtered by parent allowedBlocks
editor/SidebarTabs.vue    shared sidebar top row: tab bar (v-model, testids `sidebar-tab-{id}`) + close X (all sizes)
editor/LeftSidebar.vue    "Blocks" | "Outline" tabs (store.leftSidebarTab, survives hiding the sidebar)
editor/BlockOutline.vue   read-only tree of the page (BlockOutlineItem recursive, indent = nested ul pl-16); click selects +
                          scrolls the canvas; canvas selection expands collapsed ancestors (shared Set via outline.ts inject)
                          and scrolls the row into view
editor/scrollBlockIntoView.ts  nextTick + scroll canvas `[data-block-id]` to center (inserter + outline)
editor/BlockInserterSidebar.vue  search + categories; descriptions behind an info icon (nb-ui `InfoTip`); entries click-insert (after selection, climbing out of
                          parents whose allowedBlocks reject the type, then scroll into view) or drag in
editor/BlockSettingsPanel.vue    right sidebar: "Block" | "Page" tabs (store.rightSidebarTab; selecting a block → Block,
                          clearing → Page). Block = BlockType.settings + width/background/text colour per `supports`
                          (ColorPicker gets `paletteFor(supports.…)`),
                          "No block selected" when empty. No deselect button: X only closes the sidebar
editor/PageSettings.vue   sections in this order: "Search & sharing": meta title (≤70) + description (≤200) with counters
                          and the resulting tab title (lib/titles documentTitle + site config firm name)
                          with the page (store.pageMetaTitle/-Description); Translations (localized: a row per language
                          with its untranslated/outdated counts, click = edit it); Page: title (< sm only), status
                          "Draft" / "Published" / "Published · unpublished changes" + Publish / Publish changes +
                          Unpublish (same rules as the header: usePublishState), then slug (saved on blur/Enter via
                          store.updateSlug; disabled when locked); tags (`TagInput`, saved right away via
                          store.updateTags, not part of undo); page fields (PageFieldsSettings.vue: a section per `group`, else "More settings"; the instance's
                          `pageFields`: select / checkbox / image / text saved on change via store.setPageField,
                          content like the hero; hidden without fields); Export (JSON download)
editor/ToolbarDropdown.vue  compact inline-toolbar choice (current value + menu); text style + align, heading level. The
                          menu opens where all of it shows on the canvas (useMenuPosition)
editor/ColorPicker.vue    palette swatches (`colors` prop, default the whole theme) + none (no custom colours),
                          model = palette key
editor/SettingsSection.vue  settings section; `info` = explanation behind an info icon next to the title
editor/TextField.vue      plain text on the canvas in the view's element (`tag` + the view's classes; `prefix`/`suffix`: `core/affixedText.ts`): site typography and wrapping
                          as on the page, no measuring (hidden copy sizes the grid cell). Every built-in block's texts; exported
view/ViewBlockList.vue → ViewBlockRenderer.vue (looks up `getBlockView(name)`, core/blockViews.ts) → ViewBlockWrapper.vue
view/RichTextView.vue  renders a rich text document as elements (no v-html, unknown nodes skipped); look = rich-text.css
                    (class `rich-text`, shared with the editor field; `rich-text-inherit` on it or around it = the block's
                    text colour, headings too)
composables/        usePublishState (publish rules shared by header + Page tab: published, canPublish (saved, nothing
                    unsaved/saving, and draft or unpublished changes), publishLabel, publishHint ("Save first" / "No changes
                    to publish"), statusText, publish/unpublish = nb-ui useConfirm, then the store action), useIsMobile (shared matchMedia ref, < 768px; store + BlockWrapper), useSelection (select/clear/prev/next/parent/child), useKeyboardNav (arrows, Esc, Delete;
                    undo Ctrl/Cmd+Z, redo Ctrl/Cmd+Shift+Z or Ctrl+Y, save Ctrl/Cmd+S (also in inputs); ignores keys
                    from inside `[role=dialog|alertdialog]`, and all but save inside `[data-own-keys]` / contenteditable), useToolbarPosition
                    (rail above / below the block for the sticky toolbar, right edge at 70% of the block, clamped to `main`; follows
                    the sizes of toolbar, block and canvas), useMenuPosition (dropdown menu inside `main` / the window: right-aligned
                    or upwards without room, scrolls when it fits nowhere; both measure with core/innerRect.ts),
                    useBlockAttribute (writable computed over one attribute; translatable ones in store.editLang) +
                    useBlockText(block, key) → {value, original} (text inputs: value + the default's text while
                    translating, for placeholders) + useBlockRichText (value/original as documents, write(doc, step)), usePageText (title/meta in store.editLang + original), useMachineTranslation
                    (DeepL: available = instance machineTranslation + non-default editLang; translateMissing /
                    retranslateAll (confirm) → POST /api/translate (texts; every rich text paragraph by paragraph as `format: html`; split
                    into requests the API accepts: `translateRequests`) → store.applyTranslations; toast; errors → banner), useAutoResize (textarea grow; for instances, built-ins use TextField),
                    useBlockDrag (shared dragged-block + dropTarget state, one indicator app-wide; canDropInto:
                    allowedBlocks/parent/no self-nesting)
media/              useMediaImage (block's `mediaId` → asset/src/alt/missing from the media store + `priority` (the page's first
                    image near the top); show it with `components/MediaImage.vue`, sizes from `lib/images.ts`;
                    `media/assignMedia.ts` sets/clears the id: editor only, kept apart so views don't import the editor store), MediaActions ("Upload new" + "Choose existing"; with `replace` both sit
                    behind one "Replace" menu, kept mounted via v-show so uploads can finish; `removable` = a trash button beside them → `remove`; errors → `onError` prop, default the editor banner;
                    also used outside the editor by the site config logo/icon pickers),
                    MediaField (settings panel: preview, actions, alt of the media object, remove),
                    MediaPickerDialog (teleported modal, grid + upload; stops keydown so editor shortcuts
                    don't fire), MediaGrid (`gridClass` overrides the auto-fill columns), MediaUploadButton (hidden file input, data-testid media-upload-input)
web-editor.css       @apply component classes (.input-field, .field-label, .inner-blocks-container,
                    .inner-blocks-label, .toolbar-input, ...) + scrollbar-thin/-stable utilities;
                    imported by src/style.css
```

## Editor store (lives outside the lib: `src/stores/editor.ts`)

`useEditorStore`: blocks tree ops, selection, UI toggles (sidebars, `mobileView`), snapshot undo/redo (50: blocks + page
settings, not tags/slug), page state
(pageId/Title/Slug/Status/HasUnpublishedChanges), `editLang` (reset on load), `pageTranslations` (title/meta per code; sent with a save only when
changed) + `setPageText(code, patch)` (title/meta of any language), `pageText` (the default texts translations are checked against), `updateBlockTranslation(id, code, patch)` (history +
autosave; '' removes a key, empty languages/`translations` are removed), `applyTranslations(code, entries)` (DeepL
results: one undo step + one change), `translationStatus`
({missing, outdated} per non-default code), every translation write records its source hash, saves send `pruneTranslations(blocks)`, `isDirty` (content ≠ last saved), `publishing`,
loadPage/savePage (working copy only, skips clean)/updateSlug/publish/unpublish/closePage. Undo/redo itself = `stores/editorHistory.ts` (snapshots, grouping; `trackChange` in the store pushes + starts the autosave wait). Imports the lib's
`core/types` and calls the generated SDK (`src/api/sdk.gen`); re-exported from the barrel. Vitest `stores/editor.*.test.ts`.

## Gotchas

- All UI text goes through vue-i18n (`$t` / `useI18n`; keys under `editor.*` / `blocks.*` in
  `src/locales/admin/<code>.json`, see frontend/CLAUDE.md → Localization). Block titles/descriptions render through
  `useBlockLabels()` (`i18n/siteConfigLabels.ts`), never `blockType.title` directly. Option lists keep message keys
  (`editor/richText/align.ts`, SidebarTabs `tabs[].label`) and translate where they render.
- Editor chrome uses nb-ui: action buttons = `Button` (main action `bg="primary"`, secondary `variant="outline"
  text="primary"`, unpublish `outline` + `secondary`, `size="sm"` in sidebars, `loading` instead of "…ing" labels),
  status chips = `Badge`, close/dismiss X = `CloseButton`. Hand-rolled on purpose: header icon toggles + undo/redo
  (`.header-icon-btn`/`.toolbar-btn`, pressed state), segmented pickers (width, heading level, list type), colour
  swatches, tree/inserter/outline rows, collapsible section headers, the language rows (selection list), and
  everything rendered on the canvas (`MediaActions`, `MediaUploadButton`: inside `.site-theme` nb-ui's `primary` would
  take the instance's colour; `MediaUploadButton` also has a public `buttonClass` prop).
- Mutate blocks only through store actions (`updateBlockAttributes`, `addBlock`, ...): they push history (`group` = edits in a
  row are one step) and start the autosave wait (2 s after the last one). Page settings the same way (`setPageText`,
  `setHeroMedia`, `setPageField`); `updateTags`/`updateSlug` save at once and are no undo step. A new setting saved with the content belongs into
  the store's `pageSettings` (undo and the unsaved check read it; type in `stores/editorHistory.ts`); an input that writes only on blur gets `data-own-keys`. No saving on blur or undo/redo. Saves are serialized in `savePage` (resolves to whether all is saved).
- The editor store is a singleton: `Editor.vue` calls `loadPage` on mount / id change and `closePage` on unmount.
- SFC `<style>` blocks using `@apply` need `@reference "<relative path>/style.css";` (Tailwind v4).
- Block colours are palette keys rendered as `var(--color-<key>)` inline on the wrappers (`core/colors.ts`) — the one
  allowed inline style. Old pages may hold hex values: still rendered.
- The canvas `<main>` is `.site-theme font-sans` (instance site theme; without `font-sans` it inherits the admin's font, resolved
  outside `.site-theme`), its column `isolate` (blocks' negative-z backgrounds), the block column has `data-page-kind` /
  `data-page-template` for site CSS. Editor chrome inside it (selection ring, drop lines,
  toolbar) uses `cms-primary` / `font-cms`, never `primary` / `font-sans`, or a site theme recolours it.
- Editor store page flags from the instance config: `pageLocked` (slug input disabled), `pageEditable`
  (false: the host `PageEditor.vue` goes back to the list).
- Tailwind v3→v4 renames were applied during the port (`outline-none`→`outline-hidden`, `shadow-sm`→`shadow-xs`);
  write v4 class names.
- Wrappers add no spacing; each block pads its own root, same class in Edit and View (edit/view parity).
- Image `width` is a percent number (1–100); `blocks/image/width.ts` also reads legacy `"70%"` strings (views
  import no editor store: `useImageWidth.ts` is apart). The image
  toolbar has only the width (number inputs in `.toolbar-input` have no spinners); upload/choose live in the empty
  placeholder, replace in the settings panel (`MediaField`). Link toolbar: URL input `w-160`.
- Images reference media by id in the `mediaId` attribute (image + card; `media/useMediaImage`). Alt text
  lives on the media object (edited in the settings panel or `/admin/media`), fallback `"image"`; the caption
  is not an alt fallback. No external image URLs: nginx CSP is `img-src 'self'`.
- `data-testid`s used by e2e: `deepl-missing`, `deepl-all`, `edit-language`, `translation-hint`, `translation-<code>`, `preview-language`, `page-title`, `page-slug`, `page-save`, `page-publish`, `page-publish-icon`,
  `page-unpublish`, `page-status`, `settings-publish`, `settings-unpublish`, `page-row`, `block-drag-handle`, `inserter-block`, `drop-indicator`,
  `media-upload`, `media-upload-input`, `media-choose`, `media-replace`, `media-picker`, `media-item`, `media-alt`, `media-name`, `media-details`, `media-save`, `media-delete`,
  `sidebar-tab-blocks`, `sidebar-tab-outline`, `outline-item`, `toggle-left-sidebar`, `toggle-right-sidebar`, `toggle-mobile-view`, `editor-canvas-column`, `editor-block-column`,
  `sidebar-close-left`, `sidebar-close-right`, `sidebar-tab-page`, `sidebar-tab-block`, `mobile-block-toolbar`, `page-title-mobile`,
  `color-swatch`, `rich-text-content`, `rich-text-toolbar`, `rich-text-{style,bold,italic,underline,link,align,divider}`,
  `rich-text-link-{input,apply,remove}`; public `rich-text`.
- Blocks use container-query variants (`@md:`), never viewport `md:` (see BLOCK_SYSTEM.md). A `@container`
  element loses its content-based width: give it an explicit width (`w-full`) inside flex/shrink-to-fit parents.
- Mobile sidebar rules live in the editor store: closed by default on mobile, opening one closes the other,
  `closeInserterOnMobile()` after click-insert / outline select.
