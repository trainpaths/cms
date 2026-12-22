import { describe, expect, it } from 'vitest'
import { cleanRichText, firstParagraph, isRichTextLink, richTextSource, toRichTextLink } from './richText'
import type { RichTextNode } from './types'

const p = (...content: RichTextNode[]): RichTextNode => ({ type: 'paragraph', content })
const t = (text: string): RichTextNode => ({ type: 'text', text })

describe('cleanRichText', () => {
	it('drops defaults and foreign keys, in the key order of the API', () => {
		const editor = {
			type: 'doc',
			content: [
				{ attrs: { textAlign: null, level: 2 }, content: [t('Hi')], type: 'heading' },
				{
					type: 'paragraph',
					attrs: { textAlign: 'left' },
					content: [
						{ marks: [{ type: 'link', attrs: { href: '/a', target: null, class: 'x' } }, { type: 'bold' }], text: 'x', type: 'text' },
						{ type: 'text', text: 'y', marks: [{ type: 'link', attrs: { href: 'javascript:alert(1)' } }] },
					],
				},
				{ type: 'image' },
				{ type: 'paragraph', attrs: { textAlign: 'right' } },
			],
		} as unknown as RichTextNode
		expect(JSON.stringify(cleanRichText(editor))).toBe(
			'{"type":"doc","content":[{"type":"heading","attrs":{"level":2},"content":[{"type":"text","text":"Hi"}]},' +
				'{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"link","attrs":{"href":"/a"}},{"type":"bold"}]},' +
				'{"type":"text","text":"y"}]},{"type":"paragraph","attrs":{"textAlign":"right"}}]}',
		)
	})

	it('is null without text or a divider', () => {
		expect(cleanRichText(null)).toBeNull()
		expect(cleanRichText({ type: 'doc', content: [p(), p(t(' '), { type: 'hardBreak' })] })).toBeNull()
		expect(cleanRichText({ type: 'doc', content: [{ type: 'horizontalRule' }] })).not.toBeNull()
		expect(richTextSource({ type: 'doc', content: [p()] })).toBe('')
	})
})

it('firstParagraph skips headings and empty paragraphs', () => {
	const heading: RichTextNode = { type: 'heading', attrs: { level: 2 }, content: [t('Title')] }
	expect(firstParagraph({ type: 'doc', content: [heading, p(), p(t('One'), { type: 'hardBreak' }, t('two'))] })).toBe('One two')
	expect(firstParagraph(null)).toBe('')
})

describe('links', () => {
	it.each(['https://example.com/a?b#c', 'mailto:a@example.com', 'tel:+4144', '/about', '#anchor'])('accepts %s', (href) =>
		expect(isRichTextLink(href)).toBe(true),
	)
	it.each(['javascript:alert(1)', 'data:text/html,x', '//evil.example', '/\\evil.example', 'about', 'https://', 'mailto:', '/a b', ''])(
		'rejects %s',
		(href) => expect(isRichTextLink(href)).toBe(false),
	)
	it('completes what the owner typed', () => {
		expect(toRichTextLink(' example.com/a ')).toBe('https://example.com/a')
		expect(toRichTextLink('info@example.com')).toBe('mailto:info@example.com')
		expect(toRichTextLink('/about')).toBe('/about')
		expect(toRichTextLink('javascript:alert(1)')).toBe('')
		expect(toRichTextLink('hello')).toBe('')
	})
})
