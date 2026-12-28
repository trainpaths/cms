import type { ImportPageRequest } from '../api/types.gen'
import { textBlock } from './textBlock'
import type { BlockInstance, PageKind, PageTextTranslation } from './web-editor/core/types'

/**
 * Page export file: one page's content as JSON, to keep a copy or move it to another page/site.
 * Importing always creates a new draft (`POST /api/pages/import`); media is referenced by id only,
 * so images resolve on the same site and are reported missing elsewhere.
 */
export const PAGE_EXPORT_FORMAT = 'cms-page'
/**
 * 2: + `translations` (title/meta per language; block translations ride inside `blocks` in both). 1 still imports.
 * Translation source hashes (`translationSources`, `translations[code].sources`) and a post's `kind`,
 * `heroMediaId`, `externalUrl` and page `fields` need no new version: an API that doesn't know them ignores them (a post then imports as a page;
 * fields this site doesn't declare are dropped). Files from before posts had Text blocks: `withTextBlock`.
 */
export const PAGE_EXPORT_VERSION = 2

export interface PageExportContent {
	title: string
	slug: string
	metaTitle: string
	metaDescription: string
	translations: Record<string, PageTextTranslation>
	tags: string[]
	blocks: BlockInstance[]
	kind?: PageKind
	heroMediaId?: string | null
	fields?: Record<string, string>
	externalUrl?: string | null
}

export interface PageExport {
	format: typeof PAGE_EXPORT_FORMAT
	version: number
	exportedAt: string
	page: PageExportContent
}

export function toPageExport(page: PageExportContent, now = new Date()): PageExport {
	const {
		title,
		slug,
		metaTitle,
		metaDescription,
		translations,
		tags,
		blocks,
		kind,
		heroMediaId,
		fields,
		externalUrl,
	} = page
	return {
		format: PAGE_EXPORT_FORMAT,
		version: PAGE_EXPORT_VERSION,
		exportedAt: now.toISOString(),
		page: {
			title,
			slug,
			metaTitle,
			metaDescription,
			translations,
			tags: [...tags],
			blocks,
			...(kind === 'post' && { kind, heroMediaId: heroMediaId || null }),
			...(externalUrl && { externalUrl }),
			...(fields && Object.keys(fields).length > 0 && { fields: { ...fields } }),
		},
	}
}

/** A file that isn't a usable page export; the message (English) / `key` (message key) is meant for the user. */
export class PageExportError extends Error {
	readonly key: string
	constructor(message: string, key: string) {
		super(message)
		this.key = key
	}
}

export function pageExportFileName(slug: string): string {
	return `${slug || 'page'}.json`
}

/**
 * Reads an export file into the import request. Throws a `PageExportError` when the file
 * isn't a page export; the block tree itself is validated by the API.
 */
export function parsePageExport(text: string): ImportPageRequest {
	let data: unknown
	try {
		data = JSON.parse(text)
	} catch {
		throw new PageExportError('The file is not valid JSON.', 'admin.pageExport.invalidJson')
	}
	if (!isObject(data) || data.format !== PAGE_EXPORT_FORMAT)
		throw new PageExportError('The file is not a page export.', 'admin.pageExport.notExport')
	if (typeof data.version !== 'number' || data.version > PAGE_EXPORT_VERSION)
		throw new PageExportError('The file was exported by a newer CMS version.', 'admin.pageExport.newer')

	const page = data.page
	if (!isObject(page) || typeof page.title !== 'string' || !page.title.trim() || !Array.isArray(page.blocks))
		throw new PageExportError(
			'The page export is incomplete (title or blocks missing).',
			'admin.pageExport.incomplete',
		)
	const tags = Array.isArray(page.tags) ? page.tags.filter((t): t is string => typeof t === 'string') : []

	return {
		title: page.title,
		slug: optionalString(page.slug),
		metaTitle: optionalString(page.metaTitle),
		metaDescription: optionalString(page.metaDescription),
		tags,
		blocks: withTextBlock(page.blocks, page),
		// v1: none; shape checked by the API
		...(isObject(page.translations) && {
			translations: page.translations as Record<string, PageTextTranslation>,
		}),
		...(page.kind === 'post' && {
			kind: 'post' as const,
			heroMediaId: typeof page.heroMediaId === 'string' && page.heroMediaId ? page.heroMediaId : null,
		}),
		...(typeof page.externalUrl === 'string' && { externalUrl: page.externalUrl }),
		// values checked by the API
		...(isObject(page.fields) && { fields: page.fields as Record<string, string> }),
	}
}

/** A post's text was a field next to its blocks once (`richText`, translated in `translations`): now its first block. */
function withTextBlock(blocks: BlockInstance[], page: Record<string, unknown>): BlockInstance[] {
	const texts: Record<string, Record<string, unknown>> = {}
	const hashes: Record<string, Record<string, string>> = {}
	for (const [code, value] of Object.entries(isObject(page.translations) ? page.translations : {})) {
		if (!isObject(value) || !isObject(value.richText)) continue
		texts[code] = { text: value.richText }
		const hash = isObject(value.sources) ? value.sources.richText : null
		if (typeof hash === 'string' && hash) hashes[code] = { text: hash }
	}
	const translated = Object.keys(texts).length > 0
	if (!isObject(page.richText) && !translated) return blocks
	const text = isObject(page.richText) ? page.richText : ''
	return [
		textBlock(text, {
			...(translated && { translations: texts }),
			...(Object.keys(hashes).length > 0 && { translationSources: hashes }),
		}),
		...blocks,
	]
}

function isObject(value: unknown): value is Record<string, unknown> {
	return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function optionalString(value: unknown): string | null {
	return typeof value === 'string' ? value : null
}
