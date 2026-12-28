import type { BlockInstance, RichTextMark, RichTextNode } from './types'

/**
 * Rich text: the typed document a `richText` block attribute holds (API: `Models/Pages/RichText.cs`,
 * `Services/Pages/RichText.cs`). Shared by the public site, so no editor (Tiptap) code here: that is `editor/richText/`.
 */

/** Heading levels, "Heading 1" first: stored and rendered as h2 to h4 (the page title is the only h1). */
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

/** Longest link target the API stores (`RichText.MaxHrefLength`). */
const MAX_HREF_LENGTH = 2000

// hosts .NET's Uri accepts; browsers take more (`example.com,`). No stricter either: a stored link would get lost
const HTTP_URL =
	/^https?:\/\/([^\s@/?#\\]*@)?(\[[\da-f:.]+\]|[\w\-\u0080-\uffff]+(\.[\w\-\u0080-\uffff]+)*\.?)(:\d*)?([/?#]|$)/i

/**
 * Link targets the API accepts (`RichText.IsLink`): http(s), mailto, tel, a site path or an #anchor. Never
 * `javascript:` or `//host`. One the API refuses would block saving the whole page: `richTextLinks.json` tests both.
 */
export function isRichTextLink(href: string): boolean {
	if (href.length > MAX_HREF_LENGTH || /\s/.test(href)) return false
	if (href.startsWith('/')) return !/^\/[/\\]/.test(href)
	return /^(mailto:.|tel:.|#.)/i.test(href) || (HTTP_URL.test(href) && URL.canParse(href))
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
	return content.some((node) => node.type === 'horizontalRule' || plainText(node).trim())
		? { type: 'doc', content }
		: null
}

/** Whether an attribute value is a document (the only object the API accepts there). */
export const isRichText = (value: unknown): value is RichTextNode =>
	typeof value === 'object' && value !== null && (value as RichTextNode).type === 'doc'

/**
 * A `richText` attribute value as a cleaned document, null = no text. A plain string (text from before the documents,
 * seeds) is converted: blank line = new paragraph, line break = `hardBreak`; `align` = the block's old `alignment`
 * attribute, for strings only (a document has its own).
 */
export function toRichText(value: unknown, align?: unknown): RichTextNode | null {
	if (isRichText(value)) return cleanRichText(value)
	if (typeof value !== 'string') return null
	const attrs = align === 'center' || align === 'right' ? { attrs: { textAlign: align } as const } : {}
	const paragraphs = value
		.replace(/\r\n?/g, '\n')
		.trim()
		.split(/\n\s*\n/)
	const content = paragraphs.map((paragraph): RichTextNode => ({
		type: 'paragraph',
		...attrs,
		content: paragraph
			.split('\n')
			.flatMap((text, i): RichTextNode[] => [
				...(i ? [{ type: 'hardBreak' as const }] : []),
				{ type: 'text', text },
			]),
	}))
	return cleanRichText({ type: 'doc', content })
}

/** All text of a value on one line, whitespace collapsed (labels, previews). */
export const textOf = (value: unknown): string =>
	(toRichText(value)?.content ?? []).map(plainText).join(' ').replace(/\s+/g, ' ').trim()

/**
 * An attribute value as the string translations are checked against (`sourceHash`): strings as they are, a document as
 * its words, line breaks and link targets. Its formatting doesn't count: every translation has its own.
 */
export function textSource(value: unknown): string {
	if (!isRichText(value)) return String(value ?? '')
	const paragraphs = (cleanRichText(value)?.content ?? []).map((node) => {
		let text = ''
		let link = ''
		// a link's target after its last run: bold inside a link splits it in several
		for (const child of [...(node.content ?? []), null]) {
			const href = child?.marks?.find((mark) => mark.type === 'link')?.attrs?.href ?? ''
			if (link && href !== link) text += `<${link}>`
			link = href
			text += child?.type === 'hardBreak' ? '\n' : (child?.text ?? '')
		}
		return text
	})
	// as the plain string a text was before the documents (`toRichText`): their hashes stay valid
	return paragraphs.filter((text) => text.trim()).join('\n\n')
}

/** `blocks` with every document in the editor's form: `jsonb` reorders keys, an undone edit would look unsaved. */
export function cleanBlocks(blocks: BlockInstance[]): BlockInstance[] {
	const clean = (values: Record<string, unknown>) =>
		Object.fromEntries(
			Object.entries(values).map(([key, v]) => [key, isRichText(v) ? (cleanRichText(v) ?? '') : v]),
		)
	return blocks.map((block) => ({
		...block,
		attributes: clean(block.attributes),
		...(block.translations && {
			translations: Object.fromEntries(Object.entries(block.translations).map(([code, v]) => [code, clean(v)])),
		}),
		innerBlocks: cleanBlocks(block.innerBlocks),
	}))
}

/** The document with its formatting as one string ('' = none), to compare documents. */
export function richTextSource(doc: RichTextNode | null | undefined): string {
	const clean = cleanRichText(doc)
	return clean ? JSON.stringify(clean) : ''
}
