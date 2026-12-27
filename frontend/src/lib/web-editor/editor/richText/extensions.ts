import type { Extensions } from '@tiptap/core'
import { Link } from '@tiptap/extension-link'
import { TextAlign } from '@tiptap/extension-text-align'
import { StarterKit } from '@tiptap/starter-kit'
import { HEADING_LEVELS, isRichTextLink } from '../../core/richText'

/**
 * The schema of rich text: exactly the nodes, marks and attributes the API accepts (`core/richText.ts`).
 * Everything under `editor/richText/` is one lazy chunk, loaded with the first text on a canvas (`loadRichText`);
 * never import it statically.
 */
export const richTextExtensions: Extensions = [
	StarterKit.configure({
		heading: { levels: [...HEADING_LEVELS] },
		blockquote: false,
		bulletList: false,
		code: false,
		codeBlock: false,
		listItem: false,
		listKeymap: false,
		orderedList: false,
		strike: false,
		link: false,
		// would append a paragraph on open: an unsaved change nobody made
		trailingNode: false,
	}),
	Link.extend({
		// no target, class, title... of a pasted link
		addAttributes() {
			return { href: { default: null } }
		},
	}).configure({
		autolink: false,
		openOnClick: false,
		defaultProtocol: 'https',
		HTMLAttributes: { target: null, rel: null },
		isAllowedUri: (url) => isRichTextLink(url),
	}),
	TextAlign.configure({ types: ['heading', 'paragraph'], alignments: ['left', 'center', 'right'] }),
]

/**
 * Pasted HTML from elsewhere (Word, Google Docs, a website), before the schema drops what it doesn't know: headings
 * moved into h2 to h4 (all one level down when there is an h1, which becomes "Heading 1"), and Google Docs' wrapper
 * unpacked (a `<b>` with normal weight around everything).
 */
export function cleanPastedHtml(html: string): string {
	if (html.includes('data-pm-slice')) return html
	const { body } = new DOMParser().parseFromString(html, 'text/html')
	for (const b of body.querySelectorAll<HTMLElement>('b'))
		if (['normal', '400'].includes(b.style.fontWeight)) b.replaceWith(...b.childNodes)
	const shift = body.querySelector('h1') ? 1 : 0
	for (const heading of [...body.querySelectorAll<HTMLElement>('h1, h2, h3, h4, h5, h6')]) {
		const level = Math.min(Number(heading.tagName[1]) + shift, HEADING_LEVELS.at(-1)!)
		const renamed = body.ownerDocument.createElement(`h${level}`)
		renamed.style.textAlign = heading.style.textAlign
		renamed.append(...heading.childNodes)
		heading.replaceWith(renamed)
	}
	return body.innerHTML
}
