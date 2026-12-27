import { isRichText } from './richText'
import type { BlockInstance, PageTextTranslation, RichTextNode } from './types'

/**
 * A block tree in language `code`: attributes overlaid with that language's translations (everything but empty
 * strings: other primitives, rich text documents), `translations` removed. The default code just strips them. Mirrors `PageService.Localize` (API),
 * which does the same for the public site; the admin preview uses this one on the working copy.
 */
export function localizeBlocks(blocks: BlockInstance[], code: string, defaultCode: string): BlockInstance[] {
	return blocks.map((block) => {
		const attributes = { ...block.attributes }
		if (code !== defaultCode)
			for (const [key, value] of Object.entries(block.translations?.[code] ?? {}))
				if (value !== '' && (typeof value !== 'object' || isRichText(value))) attributes[key] = value
		return {
			id: block.id,
			name: block.name,
			attributes,
			innerBlocks: localizeBlocks(block.innerBlocks, code, defaultCode),
		}
	})
}

/** Title, meta and rich text in `code`: the translation where non-empty, else the default's. */
export function localizeText<
	T extends { title: string; metaTitle: string; metaDescription: string; richText?: RichTextNode | null },
>(
	page: T,
	translations: Record<string, PageTextTranslation>,
	code: string,
	defaultCode: string,
): T {
	const text = code === defaultCode ? undefined : translations[code]
	return {
		...page,
		title: text?.title || page.title,
		metaTitle: text?.metaTitle || page.metaTitle,
		metaDescription: text?.metaDescription || page.metaDescription,
		richText: text?.richText ?? page.richText,
	}
}
