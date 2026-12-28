import { describe, expect, it } from 'vitest'
import { pageExportFileName, parsePageExport, toPageExport, type PageExportContent } from './pageExport'

const page: PageExportContent = {
	title: 'About',
	slug: 'about',
	metaTitle: 'About us',
	metaDescription: 'Who we are',
	translations: { de: { title: 'Über uns', metaTitle: '', metaDescription: '' } },
	tags: ['team'],
	blocks: [
		{
			id: 'p1',
			name: 'paragraph',
			attributes: { text: 'Hi' },
			translations: { de: { text: 'Hallo' } },
			innerBlocks: [],
		},
	],
}

describe('page export', () => {
	it('round-trips through JSON into an import request', () => {
		const file = toPageExport(page, new Date('2026-10-06T12:00:00Z'))
		expect(file).toMatchObject({ format: 'cms-page', version: 2, exportedAt: '2026-10-06T12:00:00.000Z' })

		expect(parsePageExport(JSON.stringify(file))).toEqual({
			title: 'About',
			slug: 'about',
			metaTitle: 'About us',
			metaDescription: 'Who we are',
			tags: ['team'],
			blocks: page.blocks,
			translations: page.translations,
		})
	})

	it('tolerates missing optional fields (a version 1 file has no translations)', () => {
		const text = JSON.stringify({ format: 'cms-page', version: 1, page: { title: 'X', blocks: [] } })
		expect(parsePageExport(text)).toEqual({
			title: 'X',
			slug: null,
			metaTitle: null,
			metaDescription: null,
			tags: [],
			blocks: [],
		})
	})

	it.each([
		['not json', 'not valid JSON'],
		['[]', 'not a page export'],
		[JSON.stringify({ format: 'other', version: 1 }), 'not a page export'],
		[JSON.stringify({ format: 'cms-page', version: 3, page: {} }), 'newer CMS version'],
		[JSON.stringify({ format: 'cms-page', version: 1, page: { title: ' ', blocks: [] } }), 'incomplete'],
		[JSON.stringify({ format: 'cms-page', version: 1, page: { title: 'X' } }), 'incomplete'],
	])('rejects %s', (text, message) => {
		expect(() => parsePageExport(text)).toThrow(message)
	})

	it('carries page fields and leaves empty ones out', () => {
		const fields = { footer: 'slim' }
		expect(parsePageExport(JSON.stringify(toPageExport({ ...page, fields })))).toMatchObject({ fields })
		expect(toPageExport({ ...page, fields: {} }).page).not.toHaveProperty('fields')
	})

	it('carries the kind and hero of a post, nothing of them for a page', () => {
		const post = { kind: 'post' as const, heroMediaId: 'm1' }
		expect(parsePageExport(JSON.stringify(toPageExport({ ...page, ...post })))).toMatchObject({
			...post,
			blocks: page.blocks,
		})
		const file = toPageExport({ ...page, kind: 'page', heroMediaId: null })
		for (const key of ['kind', 'heroMediaId']) expect(file.page).not.toHaveProperty(key)
	})

	it('carries the link of an external post, nothing of it for a normal one', () => {
		const post = { kind: 'post' as const, heroMediaId: null, externalUrl: 'https://example.com/a' }
		expect(parsePageExport(JSON.stringify(toPageExport({ ...page, ...post })))).toMatchObject(post)
		expect(toPageExport({ ...page, externalUrl: null }).page).not.toHaveProperty('externalUrl')
	})

	it('turns the text of a post exported before the Text block into its first block', () => {
		const doc = (text: string) => ({
			type: 'doc',
			content: [{ type: 'paragraph', content: [{ type: 'text', text }] }],
		})
		const old = (patch: object) =>
			parsePageExport(
				JSON.stringify({ format: 'cms-page', version: 2, page: { ...page, kind: 'post', ...patch } }),
			)
		const meta = { title: '', metaTitle: '', metaDescription: '' }

		const [text, ...rest] = old({
			richText: doc('Hello'),
			translations: {
				de: { ...meta, richText: doc('Hallo'), sources: { ...meta, richText: '1a2b3c4d' } },
				fr: { ...meta, title: 'À propos' },
			},
		}).blocks
		expect(text).toEqual({
			id: expect.any(String),
			name: 'paragraph',
			attributes: { text: doc('Hello') },
			translations: { de: { text: doc('Hallo') } },
			translationSources: { de: { text: '1a2b3c4d' } },
			innerBlocks: [],
		})
		expect(rest).toEqual(page.blocks)

		expect(old({ richText: null }).blocks).toEqual(page.blocks)
		// translated only: the default stays empty
		expect(old({ translations: { de: { ...meta, richText: doc('Hallo') } } }).blocks[0]!.attributes).toEqual({
			text: '',
		})
	})

	it('names the file after the slug', () => {
		expect(pageExportFileName('about')).toBe('about.json')
		expect(pageExportFileName('')).toBe('page.json')
	})
})
