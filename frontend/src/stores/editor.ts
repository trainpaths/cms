import { ref, computed, watch } from 'vue'
import { translate } from '../i18n'
import { defineStore } from 'pinia'
import { nanoid } from 'nanoid'
import type {
	AttributeValue,
	BlockInstance,
	BlockContext,
	PageDetail,
	PageKind,
	PageStatus,
	PageTextTranslation,
	RichTextNode,
} from '../lib/web-editor/core/types'
import { DEFAULT_LANGUAGE, LANGUAGES } from '../i18n/languages'
import { hasDescendant } from '../lib/web-editor/core/nesting'
import { cleanBlocks, textSource } from '../lib/web-editor/core/richText'
import { pruneTranslations, sourceHash, translationCounts } from '../lib/web-editor/core/translatable'
import { getApiPagesById, putApiPagesById } from '../api/sdk.gen'
import { ApiError, errorMessage as describe } from '../api-error'
import { useMediaStore } from './media'
import { usePagesStore } from './pages'
import { useTagsStore } from './tags'
import { useInstanceStore } from './instance'
import { usePublicPostsStore } from './posts'
import { useIsMobile } from '../lib/web-editor/composables/useIsMobile'

type PageField = 'title' | 'metaTitle' | 'metaDescription'
type PageTextPatch = Partial<Pick<PageTextTranslation, PageField>>

/** What a post's text may be made of (its layout around them is fixed: PostContent). */
export const POST_BLOCKS = ['paragraph', 'heading', 'list', 'list-item', 'image', 'link']

/** Autosave waits for a pause in the edits: ms after the last one. */
export const AUTOSAVE_DELAY = 2000

/** Page settings saved with the content: part of every history snapshot. */
interface PageSettings {
	title: string
	metaTitle: string
	metaDescription: string
	translations: Record<string, PageTextTranslation>
	heroMediaId: string | null
	fields: Record<string, string>
}

interface Change<T> {
	before: T
	after: T
}

interface HistoryStep {
	/** Edits of the same group that follow each other are one step (typing in a text). */
	group?: string
	/** Saved on their own, right away: a step holds only its own change, undo/redo send it. */
	tags?: Change<string[]>
	slug?: Change<string>
}

interface HistoryEntry extends HistoryStep {
	blocks: BlockInstance[]
	page: PageSettings
}

export const useEditorStore = defineStore('editor', () => {
	const blocks = ref<BlockInstance[]>([])
	const pageId = ref<string | null>(null)
	const pageTitle = ref('')
	const pageSlug = ref('')
	const pageStatus = ref<PageStatus>('draft')
	// published, and the saved copy differs from the live one (from the API)
	const pageHasUnpublishedChanges = ref(false)
	const pageMetaTitle = ref('')
	const pageMetaDescription = ref('')
	/** Title/meta per non-default language code (block text translations live on the blocks). */
	const pageTranslations = ref<Record<string, PageTextTranslation>>({})
	/** Language the editor edits: the default edits `attributes`/title/meta, another code its translations. */
	const editLang = ref(DEFAULT_LANGUAGE.code)
	// from the instance config (cms.config.json): fixed slug + undeletable / opens in the editor at all (PageEditor.vue)
	const pageLocked = ref(false)
	const pageEditable = ref(true)
	const pageTags = ref<string[]>([])
	/** `post`: fixed post layout, a hero image, only text blocks (`POST_BLOCKS`). Set on create, never changes. */
	const pageKind = ref<PageKind>('page')
	/** Instance template that renders the page (`src/templates/<name>.vue`); null = the kind's layout. */
	const pageTemplate = ref<string | null>(null)
	/** Post hero image (media id), part of the content like the title. */
	const pageHeroMediaId = ref<string | null>(null)
	/** Instance page field values (`pageFields`), filled ones only; content like the title. */
	const pageFields = ref<Record<string, string>>({})
	const loading = ref(false)
	const selectedBlockId = ref<string | null>(null)
	const isMobile = useIsMobile()
	// mobile: sidebars are full-screen modals, start closed
	const showSettingsPanel = ref(!isMobile.value)
	const showInserterSidebar = ref(!isMobile.value)
	/** Desktop only: the canvas at a phone's width (header toggle); phones always edit at their own width. */
	const mobileView = ref(false)
	const leftSidebarTab = ref<'blocks' | 'outline'>('blocks')
	const rightSidebarTab = ref<'page' | 'block'>('page')
	const saveStatus = ref<'idle' | 'saving' | 'saved'>('idle')
	const publishing = ref(false)
	const errorMessage = ref<string | null>(null)
	// snapshots of blocks + page settings, the first = the page as loaded
	const history = ref<HistoryEntry[]>([])
	const historyIndex = ref(-1)
	const maxHistory = 50

	function cloneBlocks(list: BlockInstance[]): BlockInstance[] {
		return JSON.parse(JSON.stringify(list))
	}

	// what a save writes, as JSON: isDirty compares it with the last saved one (undo back to it = clean)
	function contentJson(): string {
		return JSON.stringify([
			pageTitle.value,
			pageMetaTitle.value,
			pageMetaDescription.value,
			pageTranslations.value,
			blocks.value,
			pageHeroMediaId.value,
			pageFields.value,
		])
	}
	const savedContent = ref('')
	// last saved pageTranslations: sent only when changed (single-language sites never write them)
	let savedTranslations = '{}'
	const isDirty = computed(() => !!pageId.value && contentJson() !== savedContent.value)

	/** The page's own translatable texts in the default language: core/translatable.ts. */
	const pageText = computed(() => ({
		title: pageTitle.value,
		metaTitle: pageMetaTitle.value,
		metaDescription: pageMetaDescription.value,
	}))

	const otherCodes = LANGUAGES.filter((l) => l.code !== DEFAULT_LANGUAGE.code).map((l) => l.code)
	/** Missing + outdated fields per non-default language code (header select + Page tab; one tree walk per change). */
	const translationStatus = computed(() =>
		translationCounts(blocks.value, pageText.value, pageTranslations.value, otherCodes),
	)

	// by reference: every write replaces translations and fields, none changes them in place
	function pageSettings(): PageSettings {
		return {
			title: pageTitle.value,
			metaTitle: pageMetaTitle.value,
			metaDescription: pageMetaDescription.value,
			translations: pageTranslations.value,
			heroMediaId: pageHeroMediaId.value,
			fields: pageFields.value,
		}
	}

	function restore({ blocks: list, page }: HistoryEntry): void {
		blocks.value = cloneBlocks(list)
		pageTitle.value = page.title
		pageMetaTitle.value = page.metaTitle
		pageMetaDescription.value = page.metaDescription
		pageTranslations.value = page.translations
		pageHeroMediaId.value = page.heroMediaId
		pageFields.value = page.fields
	}

	/** `edited`: the only block a grouped edit changed, none = it changed page settings. */
	function pushHistory(step: HistoryStep, edited?: BlockInstance): void {
		const { group } = step
		const last = history.value[historyIndex.value]
		if (group && last?.group === group && historyIndex.value === history.value.length - 1) {
			// typing: copy that block, not the whole page per keystroke
			const copy = edited && findBlockRecursive(edited.id, last.blocks)
			if (copy) {
				const [own] = cloneBlocks([{ ...edited, innerBlocks: [] }])
				copy.parent[copy.index] = { ...own!, innerBlocks: copy.block.innerBlocks }
			} else if (edited) last.blocks = cloneBlocks(blocks.value)
			last.page = pageSettings()
			return
		}
		history.value = history.value.slice(0, historyIndex.value + 1)
		history.value.push({ ...step, blocks: cloneBlocks(blocks.value), page: pageSettings() })
		if (history.value.length > maxHistory) {
			history.value.shift()
		}
		historyIndex.value = history.value.length - 1
	}

	function trackChange(step: HistoryStep = {}, edited?: BlockInstance): void {
		pushHistory(step, edited)
		scheduleAutosave()
	}

	let autosaveTimer: ReturnType<typeof setTimeout> | undefined

	// every change starts the wait again; any save or page change ends it. A failed one isn't repeated: the next change
	// or leaving the editor saves again
	function scheduleAutosave(): void {
		cancelAutosave()
		autosaveTimer = setTimeout(() => {
			autosaveTimer = undefined
			// title being retyped: the API refuses an empty one
			if (isDirty.value && pageTitle.value.trim()) void savePage()
		}, AUTOSAVE_DELAY)
	}

	function cancelAutosave(): void {
		clearTimeout(autosaveTimer)
		autosaveTimer = undefined
	}

	// undo/redo save no content themselves, a wait that already runs starts again
	function postponeAutosave(): void {
		if (autosaveTimer !== undefined) scheduleAutosave()
	}

	const canUndo = computed(() => historyIndex.value > 0)
	const canRedo = computed(() => historyIndex.value < history.value.length - 1)

	function undo(): void {
		if (!canUndo.value) return
		const { tags, slug } = history.value[historyIndex.value]!
		historyIndex.value--
		restore(history.value[historyIndex.value]!)
		if (tags) void saveTags(tags.before)
		if (slug) void saveSlug(slug.before)
		postponeAutosave()
	}

	function redo(): void {
		if (!canRedo.value) return
		historyIndex.value++
		const redone = history.value[historyIndex.value]!
		restore(redone)
		if (redone.tags) void saveTags(redone.tags.after)
		if (redone.slug) void saveSlug(redone.slug.after)
		postponeAutosave()
	}

	function findBlockRecursive(
		id: string,
		list: BlockInstance[] = blocks.value,
	): { block: BlockInstance; parent: BlockInstance[]; index: number } | null {
		for (let i = 0; i < list.length; i++) {
			if (list[i].id === id) {
				return { block: list[i], parent: list, index: i }
			}
			const found = findBlockRecursive(id, list[i].innerBlocks)
			if (found) return found
		}
		return null
	}

	function findBlockById(id: string): BlockInstance | null {
		return findBlockRecursive(id)?.block ?? null
	}

	function addBlock(block: BlockInstance, parentId?: string, index?: number): void {
		const target = parentId ? findBlockById(parentId)?.innerBlocks : blocks.value
		if (!target) return

		if (index !== undefined) {
			target.splice(index, 0, block)
		} else {
			target.push(block)
		}
		trackChange()
	}

	function removeBlock(id: string): void {
		const result = findBlockRecursive(id)
		if (result) {
			result.parent.splice(result.index, 1)
			trackChange()
		}
	}

	function moveBlock(id: string, direction: 'up' | 'down'): void {
		const result = findBlockRecursive(id)
		if (!result) return
		const { parent, index } = result
		const newIndex = direction === 'up' ? index - 1 : index + 1
		if (newIndex < 0 || newIndex >= parent.length) return
		const [moved] = parent.splice(index, 1)
		parent.splice(newIndex, 0, moved)
		trackChange()
	}

	function moveBlockToPosition(blockId: string, targetParentId: string | null, targetIndex: number): void {
		const result = findBlockRecursive(blockId)
		const target = targetParentId ? findBlockById(targetParentId)?.innerBlocks : blocks.value
		// checked before the block is taken out: a target that is gone or inside it would lose it
		if (!result || !target) return
		if (targetParentId && (targetParentId === blockId || hasDescendant(result.block, targetParentId))) return
		result.parent.splice(result.index, 1)
		target.splice(targetIndex, 0, result.block)
		trackChange()
	}

	function deepCloneBlock(block: BlockInstance): BlockInstance {
		return {
			id: nanoid(),
			name: block.name,
			attributes: { ...block.attributes },
			...(block.translations && { translations: JSON.parse(JSON.stringify(block.translations)) }),
			...(block.translationSources && {
				translationSources: JSON.parse(JSON.stringify(block.translationSources)),
			}),
			innerBlocks: block.innerBlocks.map(deepCloneBlock),
		}
	}

	function duplicateBlock(id: string): void {
		const result = findBlockRecursive(id)
		if (!result) return
		const clone = deepCloneBlock(result.block)
		result.parent.splice(result.index + 1, 0, clone)
		selectedBlockId.value = clone.id
		trackChange()
	}

	/** `group`: edits in a row with the same one are a single undo step. */
	function updateBlockAttributes(id: string, attrs: Record<string, AttributeValue>, group?: string): void {
		const block = findBlockById(id)
		if (block) {
			Object.assign(block.attributes, attrs)
			trackChange({ group }, block)
		}
	}

	/**
	 * Sets attribute translations of one block in language `code` (same history + autosave as
	 * `updateBlockAttributes`). An empty string removes the key; a language left empty, and then `translations`
	 * left empty, are removed too.
	 */
	function updateBlockTranslation(
		id: string,
		code: string,
		patch: Record<string, AttributeValue>,
		group?: string,
	): void {
		const block = findBlockById(id)
		if (!block) return
		setTranslation(block, code, patch)
		trackChange({ group }, block)
	}

	function setTranslation(block: BlockInstance, code: string, patch: Record<string, AttributeValue>): void {
		const translations = { ...block.translations }
		const sources = { ...block.translationSources }
		const values = { ...translations[code] }
		const hashes = { ...sources[code] }
		for (const [key, value] of Object.entries(patch)) {
			if (value === '') {
				delete values[key]
				delete hashes[key]
			} else {
				values[key] = value
				// what it was translated from: the outdated check
				hashes[key] = sourceHash(textSource(block.attributes[key]))
			}
		}
		setOrDelete(translations, code, values)
		setOrDelete(sources, code, hashes)
		if (Object.keys(translations).length) block.translations = translations
		else delete block.translations
		if (Object.keys(sources).length) block.translationSources = sources
		else delete block.translationSources
	}

	function setOrDelete<T extends object>(map: Record<string, T>, code: string, value: T): void {
		if (Object.keys(value).length) map[code] = value
		else delete map[code]
	}

	/**
	 * Machine-translated text into language `code` as **one** undo step and one change: block attributes by
	 * (blockId, key), page title/meta (`blockId` null).
	 */
	function applyTranslations(
		code: string,
		entries: { blockId: string | null; key: string; text: string | RichTextNode }[],
	): void {
		const page: PageTextPatch = {}
		for (const { blockId, key, text } of entries) {
			if (blockId !== null) {
				const block = findBlockById(blockId)
				if (block) setTranslation(block, code, { [key]: text })
			} else if (typeof text === 'string') page[key as PageField] = text
		}
		if (Object.keys(page).length) writePageText(code, page)
		trackChange()
	}

	/**
	 * Title/meta in language `code` (history + autosave); the default's own, else a translation (empty = untranslated).
	 * `group`: as in `updateBlockAttributes`.
	 */
	function setPageText(code: string, patch: PageTextPatch, group?: string): void {
		writePageText(code, patch)
		trackChange({ group })
	}

	function writePageText(code: string, patch: PageTextPatch): void {
		if (code === DEFAULT_LANGUAGE.code) {
			pageTitle.value = patch.title ?? pageTitle.value
			pageMetaTitle.value = patch.metaTitle ?? pageMetaTitle.value
			pageMetaDescription.value = patch.metaDescription ?? pageMetaDescription.value
			return
		}
		const current = pageTranslations.value[code] ?? { title: '', metaTitle: '', metaDescription: '' }
		const { sources: currentSources, ...text } = { ...current, ...patch }
		const sources = { title: '', metaTitle: '', metaDescription: '', ...currentSources }
		// what each written field was translated from (outdated check); none next to an empty one
		for (const key of ['title', 'metaTitle', 'metaDescription'] as const)
			if (key in patch) sources[key] = text[key] ? sourceHash(pageText.value[key]) : ''
		const rest = { ...pageTranslations.value }
		// key order = the API's: undone edits compare equal to the saved copy
		if (text.title || text.metaTitle || text.metaDescription)
			rest[code] = { ...text, ...(Object.values(sources).some(Boolean) && { sources }) }
		else delete rest[code]
		pageTranslations.value = rest
	}

	function selectBlock(id: string | null): void {
		selectedBlockId.value = id
	}

	function clearSelection(): void {
		selectedBlockId.value = null
	}

	// mobile: one modal at a time
	function toggleSettingsPanel(): void {
		showSettingsPanel.value = !showSettingsPanel.value
		if (showSettingsPanel.value && isMobile.value) showInserterSidebar.value = false
	}

	function toggleInserterSidebar(): void {
		showInserterSidebar.value = !showInserterSidebar.value
		if (showInserterSidebar.value && isMobile.value) showSettingsPanel.value = false
	}

	function toggleMobileView(): void {
		mobileView.value = !mobileView.value
	}

	/** Close the left modal on mobile (after insert / outline select, so the result is visible). */
	function closeInserterOnMobile(): void {
		if (isMobile.value) showInserterSidebar.value = false
	}

	// right sidebar follows selection: block selected → Block tab, cleared → Page tab
	watch(selectedBlockId, (id) => (rightSidebarTab.value = id ? 'block' : 'page'))

	watch(isMobile, (mobile) => {
		if (mobile && showInserterSidebar.value && showSettingsPanel.value) showSettingsPanel.value = false
	})

	function getBlockContext(id: string): BlockContext | null {
		function walk(list: BlockInstance[], parentId: string | null): BlockContext | null {
			for (let i = 0; i < list.length; i++) {
				if (list[i].id === id) {
					return { block: list[i], siblings: list, index: i, parentId }
				}
				const found = walk(list[i].innerBlocks, list[i].id)
				if (found) return found
			}
			return null
		}
		return walk(blocks.value, null)
	}

	function setBlocks(newBlocks: BlockInstance[]): void {
		blocks.value = newBlocks
	}

	function applyPage(page: PageDetail): void {
		useMediaStore().seed(page.media)
		pageId.value = page.id
		pageTitle.value = page.title
		pageSlug.value = page.slug
		pageStatus.value = page.status
		pageHasUnpublishedChanges.value = page.hasUnpublishedChanges
		pageMetaTitle.value = page.metaTitle
		pageMetaDescription.value = page.metaDescription
		pageTranslations.value = page.translations
		savedTranslations = JSON.stringify(page.translations)
		editLang.value = DEFAULT_LANGUAGE.code
		pageLocked.value = page.locked
		// an external post has no content: its settings are in the posts list
		pageEditable.value = page.editable && !page.externalUrl
		pageTags.value = page.tags
		pageKind.value = page.kind ?? 'page'
		pageTemplate.value = page.template || null
		pageHeroMediaId.value = page.heroMediaId || null
		pageFields.value = { ...page.fields }
		blocks.value = cleanBlocks(page.blocks)
		selectedBlockId.value = null
		cancelAutosave()
		saveStatus.value = 'idle'
		history.value = [{ blocks: cloneBlocks(blocks.value), page: pageSettings() }]
		historyIndex.value = 0
		savedContent.value = contentJson()
	}

	// bumped by every load/close: a slower, superseded load must not apply its page
	let loadSeq = 0

	/** Shows the cached copy at once (if any), then the server copy unless the user already edited. */
	async function loadPage(id: string): Promise<boolean> {
		const seq = ++loadSeq
		// before any block mounts: post lists fetch the current posts (published since the last page)
		usePublicPostsStore().invalidate()
		const pages = usePagesStore()
		const cached = pages.cached(id)
		if (cached) applyPage(cached)
		loading.value = !cached
		errorMessage.value = null
		try {
			const { data: fresh } = await getApiPagesById({ path: { id } })
			pages.remember(fresh)
			useMediaStore().seed(fresh.media)
			if (seq !== loadSeq) return false
			// tags and slug are no content edits: saved on their own
			const edits = history.value.slice(1, historyIndex.value + 1).filter((step) => !step.tags && !step.slug)
			const untouched = !isDirty.value && !edits.length
			if (!cached || (untouched && fresh.updatedAt !== cached.updatedAt)) applyPage(fresh)
			// tag edits don't bump updatedAt
			else if (!tagsInFlight) pageTags.value = fresh.tags
			return true
		} catch (err: unknown) {
			const missing = err instanceof ApiError && err.status === 404
			if (missing) pages.forget(id)
			if (seq !== loadSeq) return false
			if (missing) closePage()
			errorMessage.value = missing ? translate('admin.preview.notFound') : translate('editor.errors.load')
			return false
		} finally {
			if (seq === loadSeq) loading.value = false
		}
	}

	function closePage(): void {
		loadSeq++
		loading.value = false
		pageId.value = null
		pageTitle.value = ''
		pageSlug.value = ''
		pageStatus.value = 'draft'
		pageHasUnpublishedChanges.value = false
		pageMetaTitle.value = ''
		pageMetaDescription.value = ''
		pageTranslations.value = {}
		savedTranslations = '{}'
		editLang.value = DEFAULT_LANGUAGE.code
		pageLocked.value = false
		pageEditable.value = true
		pageTags.value = []
		pageKind.value = 'page'
		pageTemplate.value = null
		pageHeroMediaId.value = null
		pageFields.value = {}
		blocks.value = []
		selectedBlockId.value = null
		cancelAutosave()
		saveStatus.value = 'idle'
		history.value = []
		historyIndex.value = -1
		savedContent.value = ''
	}

	// Saves are serialized: a save requested while one is in flight runs once it finishes, so an
	// older snapshot can never overwrite a newer one.
	let inFlight: Promise<void> | null = null
	let saveQueued = false
	// message of the last failed save: the next one that works takes it back, other errors stay
	let saveError: string | null = null

	/** Post hero (null removes it): a content change like any other (history + autosave). */
	function setHeroMedia(id: string | null): void {
		if (id === pageHeroMediaId.value) return
		pageHeroMediaId.value = id
		trackChange()
	}

	/** One page field ('' clears it): a content change like the hero. */
	function setPageField(key: string, value: string): void {
		if (value === (pageFields.value[key] ?? '')) return
		const { [key]: _, ...others } = pageFields.value
		pageFields.value = value ? { ...others, [key]: value } : others
		trackChange()
	}

	/** Block types the inserters offer on this page: the instance's choice, and only text blocks in a post. */
	function offers(name: string): boolean {
		return useInstanceStore().isOffered(name) && (pageKind.value !== 'post' || POST_BLOCKS.includes(name))
	}

	/**
	 * Saves the working copy when it differs from the saved one; resolves to whether everything is saved now. Never
	 * publishes.
	 */
	async function savePage(): Promise<boolean> {
		cancelAutosave()
		if (inFlight) saveQueued = true
		inFlight ??= (async () => {
			do {
				saveQueued = false
				const id = pageId.value
				if (!id || !isDirty.value) break
				saveStatus.value = 'saving'
				const sent = contentJson()
				const translations = JSON.stringify(pageTranslations.value)
				try {
					const content = {
						title: pageTitle.value,
						metaTitle: pageMetaTitle.value,
						metaDescription: pageMetaDescription.value,
						// stale translations would still show publicly (core/translatable.ts)
						blocks: pruneTranslations(cloneBlocks(blocks.value)),
						...(translations !== savedTranslations && { translations: JSON.parse(translations) }),
						// "" removes it
						...(pageKind.value === 'post' && { heroMediaId: pageHeroMediaId.value ?? '' }),
						fields: pageFields.value,
					}
					const { data: page } = await putApiPagesById({ path: { id }, body: content })
					usePagesStore().applySaved(page, content)
					if (pageId.value === id) {
						savedContent.value = sent
						savedTranslations = translations
						pageHasUnpublishedChanges.value = page.hasUnpublishedChanges
					}
					saveStatus.value = 'saved'
					if (saveError && errorMessage.value === saveError) errorMessage.value = null
					saveError = null
				} catch (err: unknown) {
					saveStatus.value = 'idle'
					errorMessage.value = saveError = describe(err, translate('admin.pages.saveFailed'))
					break
				}
			} while (saveQueued)
		})().finally(() => (inFlight = null))
		await inFlight
		return !isDirty.value
	}

	/** Slug changes are saved on their own so an invalid/taken slug never blocks content saves. One undo step. */
	async function updateSlug(slug: string): Promise<boolean> {
		const id = pageId.value
		const before = pageSlug.value
		if (!(await saveSlug(slug))) return false
		const after = pageSlug.value
		if (pageId.value === id && after !== before) pushHistory({ slug: { before, after } })
		return true
	}

	// one after the other: a quick undo + redo must not arrive swapped
	let slugSaves: Promise<unknown> = Promise.resolve()

	function saveSlug(slug: string): Promise<boolean> {
		const id = pageId.value
		const save = slugSaves.then(async () => {
			if (!id) return false
			try {
				const { data: page } = await putApiPagesById({ path: { id }, body: { slug } })
				usePagesStore().applySaved(page)
				if (pageId.value === id) pageSlug.value = page.slug
				return true
			} catch (err: unknown) {
				errorMessage.value = describe(err, translate('editor.errors.slug'))
				return false
			}
		})
		slugSaves = save
		return save
	}

	// latest wins: changes made while a tag save is in flight are sent once it returns
	let tagsInFlight: Promise<void> | null = null

	/** Tags are saved on their own, right away (not part of the content autosave). One undo step. */
	function updateTags(tags: string[]): Promise<void> {
		pushHistory({ tags: { before: pageTags.value, after: tags } })
		return saveTags(tags)
	}

	function saveTags(tags: string[]): Promise<void> {
		pageTags.value = tags
		tagsInFlight ??= (async () => {
			let sent: string | null = null
			while (pageId.value && JSON.stringify(pageTags.value) !== sent) {
				sent = JSON.stringify(pageTags.value)
				try {
					const { data: page } = await putApiPagesById({
						path: { id: pageId.value },
						body: { tags: [...pageTags.value] },
					})
					usePagesStore().applySaved(page)
				} catch (err: unknown) {
					errorMessage.value = describe(err, translate('editor.errors.tags'))
					break
				}
			}
			// counts only matter where the tag filter shows them (pages list): refetch on its next load
			useTagsStore().invalidate()
		})().finally(() => (tagsInFlight = null))
		return tagsInFlight
	}

	async function setStatus(status: PageStatus, failure: string): Promise<void> {
		if (!pageId.value || publishing.value) return
		publishing.value = true
		try {
			if (inFlight) await inFlight
			const id = pageId.value
			if (!id) return
			const { data: page } = await putApiPagesById({ path: { id }, body: { status } })
			usePagesStore().applySaved(page)
			if (pageId.value === id) {
				pageStatus.value = page.status
				pageHasUnpublishedChanges.value = page.hasUnpublishedChanges
			}
		} catch (err: unknown) {
			errorMessage.value = describe(err, failure)
		} finally {
			publishing.value = false
		}
	}

	/** Publishes the saved copy (the controls require a save first: unsaved edits never go live). */
	function publish(): Promise<void> {
		return setStatus('published', translate('editor.errors.publish'))
	}

	/** Takes the page off the public site; the live copy is kept server-side. */
	function unpublish(): Promise<void> {
		return setStatus('draft', translate('editor.errors.unpublish'))
	}

	function dismissError(): void {
		errorMessage.value = null
	}

	return {
		blocks,
		pageId,
		pageTitle,
		pageSlug,
		pageStatus,
		pageHasUnpublishedChanges,
		pageMetaTitle,
		pageMetaDescription,
		pageTranslations,
		editLang,
		translationStatus,
		pageLocked,
		pageEditable,
		pageKind,
		pageTemplate,
		pageHeroMediaId,
		pageText,
		pageFields,
		setPageField,
		offers,
		setHeroMedia,
		pageTags,
		loading,
		selectedBlockId,
		showSettingsPanel,
		showInserterSidebar,
		mobileView,
		toggleMobileView,
		leftSidebarTab,
		rightSidebarTab,
		saveStatus,
		isDirty,
		publishing,
		errorMessage,
		dismissError,
		canUndo,
		canRedo,
		undo,
		redo,
		findBlockById,
		addBlock,
		removeBlock,
		moveBlock,
		moveBlockToPosition,
		duplicateBlock,
		updateBlockAttributes,
		updateBlockTranslation,
		applyTranslations,
		setPageText,
		setBlocks,
		selectBlock,
		clearSelection,
		toggleSettingsPanel,
		toggleInserterSidebar,
		closeInserterOnMobile,
		getBlockContext,
		loadPage,
		closePage,
		savePage,
		updateSlug,
		updateTags,
		publish,
		unpublish,
	}
})
