import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { AUTOSAVE_DELAY, useEditorStore } from './editor'
import { getApiPagesById, putApiPagesById } from '../api/sdk.gen'
import type { BlockInstance, PageDetail, RichTextNode } from '../lib/web-editor/core/types'

vi.mock('../api/sdk.gen', () => ({ getApiPagesById: vi.fn(), putApiPagesById: vi.fn() }))

const doc = (text: string): RichTextNode => ({
	type: 'doc',
	content: [{ type: 'paragraph', content: [{ type: 'text', text }] }],
})

const text = (value: unknown): BlockInstance => ({
	id: 't',
	name: 'paragraph',
	attributes: { text: value },
	innerBlocks: [],
})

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
		vi.useFakeTimers()
		setActivePinia(createPinia())
		vi.mocked(putApiPagesById).mockReset()
		vi.mocked(putApiPagesById).mockResolvedValue({ data: post() } as never)
	})

	afterEach(() => vi.useRealTimers())

	it('is clean after loading, whatever key order jsonb returned, and again after typing back', async () => {
		const stored = JSON.parse(
			'{"type":"doc","content":[{"type":"paragraph","content":[{"text":"Hello","type":"text"}]}]}',
		)
		const store = await load(post({ blocks: [text(stored)] }))
		expect(store.isDirty).toBe(false)
		store.updateBlockAttributes('t', { text: doc('Changed') })
		expect(store.isDirty).toBe(true)
		store.updateBlockAttributes('t', { text: doc('Hello') })
		expect(store.isDirty).toBe(false)
	})

	it('is autosaved once, after a pause in the typing, which stays one undo step', async () => {
		const store = await load(post({ blocks: [text('')] }))
		for (const word of ['a', 'ab', 'abc', 'abcd']) {
			store.updateBlockAttributes('t', { text: doc(word) }, 'typing')
			await vi.advanceTimersByTimeAsync(AUTOSAVE_DELAY - 1)
		}
		expect(putApiPagesById).not.toHaveBeenCalled()
		await vi.advanceTimersByTimeAsync(1)
		expect(putApiPagesById).toHaveBeenCalledOnce()
		expect(sentBody().blocks![0]!.attributes!.text).toEqual(doc('abcd'))
		expect(store.isDirty).toBe(false)
		store.undo()
		expect(store.findBlockById('t')!.attributes.text).toBe('')
	})

	it('typing in a nested text is redone as typed, its neighbours untouched', async () => {
		const list = (inner: BlockInstance[]): BlockInstance => ({
			id: 'l',
			name: 'list',
			attributes: {},
			innerBlocks: inner,
		})
		const store = await load(post({ blocks: [list([text('')]), { ...text('Other'), id: 'o' }] }))
		for (const word of ['a', 'ab']) store.updateBlockAttributes('t', { text: doc(word) }, 'typing')
		store.updateBlockTranslation('t', 'de', { text: doc('x') }, 'german')
		store.updateBlockTranslation('t', 'de', { text: '' }, 'german')
		const typed = JSON.stringify(store.blocks)
		store.removeBlock('o')
		store.undo()
		expect(JSON.stringify(store.blocks)).toBe(typed)
		store.undo()
		store.undo()
		expect(store.findBlockById('t')!.attributes.text).toBe('')
		store.redo()
		expect(store.findBlockById('t')!.attributes.text).toEqual(doc('ab'))
	})

	it('a save before the pause is over replaces the autosave; leaving the page ends it', async () => {
		const store = await load(post({ blocks: [text('')] }))
		store.updateBlockAttributes('t', { text: doc('a') })
		await store.savePage()
		await vi.advanceTimersByTimeAsync(AUTOSAVE_DELAY * 2)
		expect(putApiPagesById).toHaveBeenCalledOnce()
		store.updateBlockAttributes('t', { text: doc('b') })
		store.closePage()
		expect(vi.getTimerCount()).toBe(0)
	})

	it('a block dropped on a container that is gone, or into itself, stays where it is', async () => {
		const outer: BlockInstance = { id: 'l', name: 'list', attributes: {}, innerBlocks: [text('Inside')] }
		const store = await load(post({ blocks: [outer, { ...text('Other'), id: 'o' }] }))
		const before = JSON.stringify(store.blocks)
		store.moveBlockToPosition('o', 'gone', 0)
		store.moveBlockToPosition('l', 'l', 0)
		store.moveBlockToPosition('l', 't', 0)
		expect(JSON.stringify(store.blocks)).toBe(before)
		store.moveBlockToPosition('o', 'l', 0)
		expect(store.blocks.map((b) => b.id)).toEqual(['l'])
		expect(store.findBlockById('l')!.innerBlocks.map((b) => b.id)).toEqual(['o', 't'])
	})

	it('page text written after a machine translation is a step of its own', async () => {
		const store = await load()
		store.applyTranslations('de', [{ blockId: null, key: 'title', text: 'DeepL' }])
		store.setPageText('de', { title: 'Reviewed' })
		store.undo()
		expect(store.pageTranslations.de!.title).toBe('DeepL')
		store.undo()
		expect(store.pageTranslations).toEqual({})
		store.redo()
		store.redo()
		expect(store.pageTranslations.de!.title).toBe('Reviewed')
	})
})
