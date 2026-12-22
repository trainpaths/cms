import type { RichTextMark, RichTextNode } from './types'

/**
 * A post's rich text: the typed document of `Page.RichText` (API: `Models/Pages/RichText.cs`, `Services/Pages/RichText.cs`).
 * Shared by the public site, so no editor (Tiptap) code here: that is `editor/richText/`.
 */

/** What a save sends for "no text": the API stores a document without content as null. */
export const EMPTY_RICH_TEXT: RichTextNode = { type: 'doc', content: [] }

/** Heading levels, "Heading 1" first: stored and rendered as h2 to h4 (the post title is the page's only h1). */
export const HEADING_LEVELS = [2, 3, 4] as const

const MARKS = ['bold', 'italic', 'underline', 'link']

/** Text of one paragraph or heading, line breaks as spaces. */
export function plainText(node: RichTextNode): string {
	return (node.content ?? []).map((child) => (child.type === 'hardBreak' ? ' ' : (child.text ?? ''))).join('')
}

/** Text of the first non-empty paragraph (no headings), '' when there is none. Mirrors `RichText.FirstParagraph`. */
export function firstParagraph(doc: RichTextNode | null | undefined): string {
	for (const node of doc?.content ?? []) {
		const text = node.type === 'paragraph' ? plainText(node).trim() : ''
		if (text) return text
	}
	return ''
}

/**
 * Link targets the API accepts (`RichText.IsLink`): http(s), mailto, tel, a site path or an #anchor. Never
 * `javascript:` or `//host`.
 */
export function isRichTextLink(href: string): boolean {
	if (/\s/.test(href)) return false
	if (href.startsWith('/')) return !/^\/[/\\]/.test(href)
	return /^(https?:\/\/[^/?#]+|mailto:.|tel:.|#.)/i.test(href) && (!/^http/i.test(href) || URL.canParse(href))
}

/** What the owner typed as a link target, completed: `example.com` → https, `a@example.com` → mailto. '' = unusable. */
export function toRichTextLink(input: string): string {
	const value = input.trim()
	if (isRichTextLink(value)) return value
	if (/^[^\s@/:]+@[^\s@/:]+\.[^\s@/:]+$/.test(value)) return `mailto:${value}`
	if (/^[^\s/:?#@]+\.[^\s/:?#@]{2,}(:\d+)?([/?#]\S*)?$/.test(value) && isRichTextLink(`https://${value}`))
		return `https://${value}`
	return ''
}

function cleanMarks(marks: RichTextNode['marks']): RichTextMark[] {
	return (marks ?? []).flatMap((mark): RichTextMark[] => {
		if (!MARKS.includes(mark.type)) return []
		if (mark.type !== 'link') return [{ type: mark.type }]
		const href = mark.attrs?.href ?? ''
		return isRichTextLink(href) ? [{ type: 'link', attrs: { href } }] : []
	})
}

/**
 * The document as the API stores and returns it (`RichText.Normalize`: same keys, same order, defaults left out), or
 * null when it has neither text nor a divider. Equal documents have equal JSON: the dirty check and the source hash of
 * translations rely on it.
 */
export function cleanRichText(doc: RichTextNode | null | undefined): RichTextNode | null {
	const content = (doc?.content ?? []).flatMap((node): RichTextNode[] => {
		if (node.type === 'horizontalRule') return [{ type: 'horizontalRule' }]
		if (node.type !== 'paragraph' && node.type !== 'heading') return []
		const textAlign = node.attrs?.textAlign
		const attrs = {
			...(node.type === 'heading' && { level: node.attrs?.level ?? HEADING_LEVELS[0] }),
			...((textAlign === 'center' || textAlign === 'right') && { textAlign }),
		}
		const inline = (node.content ?? []).flatMap((child): RichTextNode[] => {
			const marks = cleanMarks(child.marks)
			if (child.type === 'hardBreak') return [{ type: 'hardBreak', ...(marks.length > 0 && { marks }) }]
			if (child.type !== 'text' || !child.text) return []
			return [{ type: 'text', text: child.text, ...(marks.length > 0 && { marks }) }]
		})
		return [
			{
				type: node.type,
				...(Object.keys(attrs).length > 0 && { attrs }),
				...(inline.length > 0 && { content: inline }),
			},
		]
	})
	return content.some((node) => node.type === 'horizontalRule' || plainText(node).trim()) ? { type: 'doc', content } : null
}

/** The document as one string ('' = none): what the outdated check hashes and compares. */
export function richTextSource(doc: RichTextNode | null | undefined): string {
	const clean = cleanRichText(doc)
	return clean ? JSON.stringify(clean) : ''
}
