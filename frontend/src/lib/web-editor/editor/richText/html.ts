import { getSchema } from '@tiptap/core'
import { DOMSerializer, DOMParser as SchemaParser, type Node, type Schema } from '@tiptap/pm/model'
import { cleanRichText } from '../../core/richText'
import type { RichTextNode } from '../../core/types'
import { richTextExtensions } from './extensions'

let cached: Schema | undefined
const schema = () => (cached ??= getSchema(richTextExtensions))

const hasText = (node: Node) => node.isTextblock && node.textContent.trim().length > 0

/**
 * Inline HTML of every paragraph and heading with text, in order (bold as `<strong>`, links as `<a href>`): what a
 * translation service gets, so the formatting stays on the right words.
 */
export function toHtmlParts(doc: RichTextNode): string[] {
	const serializer = DOMSerializer.fromSchema(schema())
	const parts: string[] = []
	schema()
		.nodeFromJSON(doc)
		.forEach((node) => {
			if (!hasText(node)) return
			const element = document.createElement('div')
			element.append(serializer.serializeFragment(node.content))
			parts.push(element.innerHTML)
		})
	return parts
}

/**
 * `doc` with the text of its paragraphs and headings replaced by `parts` (as `toHtmlParts` gave them, translated).
 * Read through the schema, so markup it doesn't know is dropped; levels, alignment and dividers stay.
 */
export function fromHtmlParts(doc: RichTextNode, parts: string[]): RichTextNode | null {
	const parser = SchemaParser.fromSchema(schema())
	const content: RichTextNode[] = []
	let next = 0
	schema()
		.nodeFromJSON(doc)
		.forEach((node) => {
			// parseFromString: an inert document, nothing in it loads or runs
			const translated = hasText(node)
				? parser.parse(new DOMParser().parseFromString(parts[next++] ?? '', 'text/html').body, {
						topNode: node.type.create(node.attrs),
					})
				: node
			content.push(translated.toJSON() as RichTextNode)
		})
	return cleanRichText({ type: 'doc', content })
}
