import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useEditorStore } from './editor'
import { getApiPagesById, putApiPagesById } from '../api/sdk.gen'
import type { PageDetail, RichTextNode } from '../lib/web-editor/core/types'
import { pageFieldState, sourceHash } from '../lib/web-editor/core/translatable'
import { EMPTY_RICH_TEXT, richTextSource } from '../lib/web-editor/core/richText'

vi.mock('../api/sdk.gen', () => ({ getApiPagesById: vi.fn(), putApiPagesById: vi.fn() }))

const doc = (text: string): RichTextNode => ({ type: 'doc', content: [{ type: 'paragraph', content: [{ type: 'text', text }] }] })

const post = (patch: Partial<PageDetail> = {}): PageDetail => ({
	id: 'p1',
	title: 'Post',
	slug: 'post',
	status: 'draft',
	tags: [],
	blocks: [],
	media: [],
	createdAt: '2026-01-01T00:00:00Z',
	updatedAt: '2026-01-01T00:00:00Z',
	publishedAt: null,
	hasUnpublishedChanges: false,
	template: null,
	locked: false,
	editable: true,
	metaTitle: '',
	metaDescription: '',
	translations: {},
	kind: 'post',
	heroMediaId: null,
	fields: {},
	richText: doc('Hello'),
	...patch,
})

async function load(page = post()) {
	vi.mocked(getApiPagesById).mockResolvedValue({ data: page } as never)
	const store = useEditorStore()
	await store.loadPage('p1')
	return store
}

const sentBody = () => vi.mocked(putApiPagesById).mock.lastCall![0].body!

describe('rich text of a post in the editor store', () => {
	beforeEach(() => {
		setActivePinia(createPinia())
		vi.mocked(putApiPagesById).mockReset()
		vi.mocked(putApiPagesById).mockResolvedValue({ data: post() } as never)
	})

	it('is clean after loading, dirty after an edit, clean again when undone', async () => {
		const store = await load()
		expect(store.isDirty).toBe(false)
		store.setRichText(doc('Changed'))
		expect(store.isDirty).toBe(true)
		store.setRichText(doc('Hello'))
		expect(store.isDirty).toBe(false)
	})

	it('is saved with the content, counted towards autosave, removed with an empty document', async () => {
		const store = await load()
		for (const text of ['a', 'ab', 'abc', 'abcd']) store.setRichText(doc(text))
		await store.savePage()
		expect(sentBody().richText).toEqual(doc('abcd'))
		expect(store.isDirty).toBe(false)

		store.setRichText(null)
		await store.savePage()
		expect(sentBody().richText).toEqual(EMPTY_RICH_TEXT)
	})

	it('is not sent for a page (the API rejects it)', async () => {
		const store = await load(post({ kind: 'page', richText: null }))
		store.pageTitle = 'New'
		await store.savePage()
		expect(sentBody()).not.toHaveProperty('richText')
	})

	it('writes the translation of the edited language, outdated once the default changes', async () => {
		const store = await load()
		expect(store.translationStatus.de).toEqual({ missing: 2, outdated: 0 })
		store.editLang = 'de'
		store.setRichText(doc('Hallo'))
		expect(store.pageRichText).toEqual(doc('Hello'))
		expect(store.pageTranslations.de!.richText).toEqual(doc('Hallo'))
		expect(store.pageTranslations.de!.sources!.richText).toBe(sourceHash(richTextSource(doc('Hello'))))
		expect(store.translationStatus.de).toEqual({ missing: 1, outdated: 0 })

		// a title translation leaves the rich text and its hash alone
		store.setPageText('de', { title: 'Beitrag' })
		expect(store.pageTranslations.de!.richText).toEqual(doc('Hallo'))
		expect(store.translationStatus.de).toEqual({ missing: 0, outdated: 0 })

		store.editLang = 'en'
		store.setRichText(doc('Hello again'))
		expect(pageFieldState(store.pageText, store.pageTranslations, 'richText', 'de')).toBe('outdated')
		expect(store.translationStatus.de).toEqual({ missing: 0, outdated: 1 })
	})

	it('emptying the only translation removes the language', async () => {
		const store = await load()
		store.setPageText('de', { richText: doc('Hallo') })
		store.setPageText('de', { richText: null })
		expect(store.pageTranslations).toEqual({})
		expect(store.isDirty).toBe(false)
	})

	it('undo of a machine translation keeps what was written since for redo', async () => {
		const store = await load()
		store.applyTranslations('de', [{ blockId: null, key: 'richText', text: doc('DeepL') }])
		store.setPageText('de', { richText: doc('Reviewed') })
		store.undo()
		expect(store.pageTranslations).toEqual({})
		store.redo()
		expect(store.pageTranslations.de!.richText).toEqual(doc('Reviewed'))
	})
})
