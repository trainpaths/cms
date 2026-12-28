import { describe, expect, it } from 'vitest'
import {
	cleanBlocks,
	cleanRichText,
	firstParagraph,
	isRichTextLink,
	richTextSource,
	textOf,
	textSource,
	toRichText,
	toRichTextLink,
} from './richText'
import links from './richTextLinks.json'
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
						{
							marks: [
								{ type: 'link', attrs: { href: '/a', target: null, class: 'x' } },
								{ type: 'bold' },
							],
							text: 'x',
							type: 'text',
						},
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

describe('toRichText', () => {
	it('converts a plain string: blank line = paragraph, line break = hardBreak', () => {
		expect(toRichText('One\r\ntwo\n \n\nThree\n')).toEqual({
			type: 'doc',
			content: [p(t('One'), { type: 'hardBreak' }, t('two')), p(t('Three'))],
		})
		expect(toRichText('Hi', 'left')).toEqual({ type: 'doc', content: [p(t('Hi'))] })
	})

	it('the old alignment counts for strings, a document has its own', () => {
		const centered = { type: 'doc', content: [{ ...p(t('Hi')), attrs: { textAlign: 'center' } }] }
		expect(toRichText('Hi', 'center')).toEqual(centered)
		expect(toRichText(centered, 'right')).toEqual(centered)
	})

	it.each([undefined, null, '', ' \n\n ', 3, { type: 'paragraph' }, { type: 'doc' }])('no text: %j', (value) =>
		expect(toRichText(value)).toBeNull(),
	)
})

it('textOf / textSource read strings and documents', () => {
	const doc: RichTextNode = { type: 'doc', content: [p(t('One'), { type: 'hardBreak' }, t('two')), p(t('three'))] }
	expect(textOf(doc)).toBe('One two three')
	expect(textOf(' One\n\ntwo ')).toBe('One two')
	// a string's source is the string: hashes recorded before the documents stay valid
	expect(textSource('One\n\ntwo')).toBe('One\n\ntwo')
	expect(textSource(doc)).toBe('One\ntwo\n\nthree')
	expect(textSource(toRichText('One\ntwo\n\nthree'))).toBe('One\ntwo\n\nthree')
	expect(textSource(undefined)).toBe('')
})

it('textSource: formatting makes no difference, words and link targets do', () => {
	const link = (text: string, href: string, bold = false): RichTextNode => ({
		type: 'text',
		text,
		marks: [...(bold ? [{ type: 'bold' } as const] : []), { type: 'link', attrs: { href } }],
	})
	const source = (...content: RichTextNode[]) => textSource({ type: 'doc', content })
	const plain = source(p(t('See '), link('our team', '/team'), t('.')))
	expect(
		source(
			{
				type: 'heading',
				attrs: { level: 2, textAlign: 'center' },
				content: [t('See '), link('our ', '/team', true), link('team', '/team'), t('.')],
			},
			{ type: 'horizontalRule' },
			p(),
		),
	).toBe(plain)
	expect(source(p(t('See '), link('our team', '/about'), t('.')))).not.toBe(plain)
	expect(source(p(t('See our team.')))).not.toBe(plain)
	expect(source({ type: 'horizontalRule' })).toBe('')
})

it("cleanBlocks puts documents in the editor's key order, attributes and translations at every depth", () => {
	// as jsonb returns it: shorter keys first
	const stored = {
		type: 'doc',
		content: [{ type: 'paragraph', content: [{ text: 'x', type: 'text', marks: [{ type: 'bold' }] }] }],
	}
	const block = {
		id: 'a',
		name: 'paragraph',
		attributes: { text: stored, n: 1 },
		translations: { de: { text: stored } },
		innerBlocks: [],
	}
	const [outer] = cleanBlocks([{ id: 'b', name: 'card', attributes: { title: 'T' }, innerBlocks: [block] }])
	const clean = JSON.stringify(cleanRichText(stored as RichTextNode))
	expect(outer!.attributes).toEqual({ title: 'T' })
	expect(JSON.stringify(outer!.innerBlocks[0]!.attributes)).toBe(`{"text":${clean},"n":1}`)
	expect(JSON.stringify(outer!.innerBlocks[0]!.translations)).toBe(`{"de":{"text":${clean}}}`)
})

it('firstParagraph skips headings and empty paragraphs', () => {
	const heading: RichTextNode = { type: 'heading', attrs: { level: 2 }, content: [t('Title')] }
	expect(firstParagraph({ type: 'doc', content: [heading, p(), p(t('One'), { type: 'hardBreak' }, t('two'))] })).toBe(
		'One two',
	)
	expect(firstParagraph(null)).toBe('')
})

describe('links', () => {
	// the API's tests read the same list (RichTextTests)
	it.each(links.accepted)('accepts %s', (href) => expect(isRichTextLink(href)).toBe(true))
	it.each(links.rejected)('rejects %j', (href) => expect(isRichTextLink(href)).toBe(false))
	it('at most 2000 characters', () => {
		const ofLength = (length: number) => 'https://example.com/'.padEnd(length, 'a')
		expect(isRichTextLink(ofLength(2000))).toBe(true)
		expect(isRichTextLink(ofLength(2001))).toBe(false)
	})
	it('completes what the owner typed', () => {
		expect(toRichTextLink(' example.com/a ')).toBe('https://example.com/a')
		expect(toRichTextLink('info@example.com')).toBe('mailto:info@example.com')
		expect(toRichTextLink('/about')).toBe('/about')
		expect(toRichTextLink('javascript:alert(1)')).toBe('')
		expect(toRichTextLink('hello')).toBe('')
		expect(toRichTextLink('example.com,')).toBe('')
	})
})
