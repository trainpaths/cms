import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useEditorStore } from './editor'
import { usePageText } from '../lib/web-editor/composables/usePageText'
import { getApiPagesById, putApiPagesById } from '../api/sdk.gen'
import type { PageDetail } from '../lib/web-editor/core/types'

vi.mock('../api/sdk.gen', () => ({ getApiPagesById: vi.fn(), putApiPagesById: vi.fn() }))

const page: PageDetail = {
	id: 'p1',
	title: 'Page',
	slug: 'page',
	status: 'draft',
	tags: ['old'],
	blocks: [{ id: 'h', name: 'heading', attributes: { text: 'a' }, innerBlocks: [] }],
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
	fields: { color: 'red' },
}

const put = vi.mocked(putApiPagesById)

describe('undo/redo of page settings', () => {
	let store: ReturnType<typeof useEditorStore>

	beforeEach(async () => {
		vi.useFakeTimers()
		setActivePinia(createPinia())
		put.mockReset()
		put.mockImplementation((async ({ body }: { body: object }) => ({ data: { ...page, ...body } })) as never)
		vi.mocked(getApiPagesById).mockResolvedValue({ data: structuredClone(page) } as never)
		store = useEditorStore()
		await store.loadPage('p1')
	})
	afterEach(() => vi.useRealTimers())

	it('a typed title is one step, typing after a new focus the next', () => {
		const title = usePageText('title')
		for (const text of ['A', 'Ab', 'Abc']) title.value.value = text
		title.startStep()
		title.value.value = 'Abcd'
		store.undo()
		expect(store.pageTitle).toBe('Abc')
		store.undo()
		expect(store.pageTitle).toBe('Page')
		expect(store.canUndo).toBe(false)
		expect(store.isDirty).toBe(false)
		store.redo()
		expect(store.pageTitle).toBe('Abc')
	})

	it('settings and blocks are undone in the order they were changed', () => {
		usePageText('title').value.value = 'New'
		store.updateBlockAttributes('h', { text: 'b' })
		usePageText('metaDescription').value.value = 'Meta'
		store.undo()
		expect([store.pageTitle, store.findBlockById('h')!.attributes.text, store.pageMetaDescription]).toEqual([
			'New',
			'b',
			'',
		])
		store.undo()
		expect([store.pageTitle, store.findBlockById('h')!.attributes.text]).toEqual(['New', 'a'])
		store.undo()
		expect(store.pageTitle).toBe('Page')
	})

	it('hero and page fields; setting the same value again is no step', () => {
		store.setPageField('color', 'red')
		store.setHeroMedia(null)
		expect(store.canUndo).toBe(false)
		store.setHeroMedia('m1')
		store.setPageField('color', '')
		store.undo()
		expect(store.pageFields).toEqual({ color: 'red' })
		expect(store.pageHeroMediaId).toBe('m1')
		store.undo()
		expect(store.pageHeroMediaId).toBeNull()
		expect(store.isDirty).toBe(false)
	})

	it('tags and slug are no steps: undo takes back the content edit before them and sends nothing', async () => {
		usePageText('title').value.value = 'New'
		await store.updateTags(['old', 'new'])
		await store.updateSlug('renamed')
		put.mockClear()
		store.undo()
		await vi.advanceTimersByTimeAsync(0)
		expect(store.pageTitle).toBe('Page')
		expect(store.canUndo).toBe(false)
		expect(store.canRedo).toBe(true)
		expect([store.pageTags, store.pageSlug]).toEqual([['old', 'new'], 'renamed'])
		expect(put).not.toHaveBeenCalled()
	})
})
