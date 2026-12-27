import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useEditorStore } from './editor'
import { getApiPagesById, putApiPagesById } from '../api/sdk.gen'
import type { BlockInstance, PageDetail, RichTextNode } from '../lib/web-editor/core/types'

vi.mock('../api/sdk.gen', () => ({ getApiPagesById: vi.fn(), putApiPagesById: vi.fn() }))

const doc = (text: string): RichTextNode => ({ type: 'doc', content: [{ type: 'paragraph', content: [{ type: 'text', text }] }] })

const text = (value: unknown): BlockInstance => ({ id: 't', name: 'paragraph', attributes: { text: value }, innerBlocks: [] })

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
	...patch,
})

async function load(page = post()) {
	vi.mocked(getApiPagesById).mockResolvedValue({ data: page } as never)
	const store = useEditorStore()
	await store.loadPage('p1')
	return store
}

const sentBody = () => vi.mocked(putApiPagesById).mock.lastCall![0].body!

describe('Text blocks in the editor store', () => {
	beforeEach(() => {
		setActivePinia(createPinia())
		vi.mocked(putApiPagesById).mockReset()
		vi.mocked(putApiPagesById).mockResolvedValue({ data: post() } as never)
	})

	it('is clean after loading, whatever key order jsonb returned, and again after typing back', async () => {
		const stored = JSON.parse('{"type":"doc","content":[{"type":"paragraph","content":[{"text":"Hello","type":"text"}]}]}')
		const store = await load(post({ blocks: [text(stored)] }))
		expect(store.isDirty).toBe(false)
		store.updateBlockAttributes('t', { text: doc('Changed') })
		expect(store.isDirty).toBe(true)
		store.updateBlockAttributes('t', { text: doc('Hello') })
		expect(store.isDirty).toBe(false)
	})

	it('is saved with the blocks, counted towards autosave even within one undo step', async () => {
		const store = await load(post({ blocks: [text('')] }))
		for (const word of ['a', 'ab', 'abc', 'abcd']) store.updateBlockAttributes('t', { text: doc(word) }, 'typing')
		expect(putApiPagesById).toHaveBeenCalledOnce()
		await store.savePage()
		expect(sentBody().blocks![0]!.attributes!.text).toEqual(doc('abcd'))
		expect(store.isDirty).toBe(false)
		store.undo()
		expect(store.findBlockById('t')!.attributes.text).toBe('')
	})

	it('undo of a machine translation keeps page text written since for redo', async () => {
		const store = await load()
		store.applyTranslations('de', [{ blockId: null, key: 'title', text: 'DeepL' }])
		store.setPageText('de', { title: 'Reviewed' })
		store.undo()
		expect(store.pageTranslations).toEqual({})
		store.redo()
		expect(store.pageTranslations.de!.title).toBe('Reviewed')
	})
})
