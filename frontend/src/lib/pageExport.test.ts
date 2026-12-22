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
		{ id: 'p1', name: 'paragraph', attributes: { text: 'Hi' }, translations: { de: { text: 'Hallo' } }, innerBlocks: [] },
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

	it('carries the kind, hero and rich text of a post, nothing of them for a page', () => {
		const richText = { type: 'doc' as const, content: [{ type: 'horizontalRule' as const }] }
		const post = { kind: 'post' as const, heroMediaId: 'm1', richText }
		expect(parsePageExport(JSON.stringify(toPageExport({ ...page, ...post })))).toMatchObject(post)
		const file = toPageExport({ ...page, kind: 'page', heroMediaId: null, richText: null })
		for (const key of ['kind', 'heroMediaId', 'richText']) expect(file.page).not.toHaveProperty(key)
	})

	it('names the file after the slug', () => {
		expect(pageExportFileName('about')).toBe('about.json')
		expect(pageExportFileName('')).toBe('page.json')
	})
})
