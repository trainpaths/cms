import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { AUTOSAVE_DELAY, useEditorStore } from './editor'
import { usePageText } from '../lib/web-editor/composables/usePageText'
import { getApiPagesById, putApiPagesById } from '../api/sdk.gen'
import { ApiError } from '../api-error'
import type { PageDetail } from '../lib/web-editor/core/types'

vi.mock('../api/sdk.gen', () => ({ getApiPagesById: vi.fn(), putApiPagesById: vi.fn() }))

const page: PageDetail = {
	id: 'p1',
	title: 'Page',
	slug: 'page',
	status: 'draft',
	tags: [],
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
	kind: 'page',
	heroMediaId: null,
	fields: {},
}

const put = vi.mocked(putApiPagesById)
const wait = (ms: number) => vi.advanceTimersByTimeAsync(ms)

describe('editor saving', () => {
	let store: ReturnType<typeof useEditorStore>

	beforeEach(async () => {
		vi.useFakeTimers()
		setActivePinia(createPinia())
		put.mockReset()
		put.mockResolvedValue({ data: page } as never)
		vi.mocked(getApiPagesById).mockResolvedValue({ data: structuredClone(page) } as never)
		store = useEditorStore()
		await store.loadPage('p1')
	})
	afterEach(() => vi.useRealTimers())

	it('undo and redo save nothing, but leaving the page still would', async () => {
		store.updateBlockAttributes('h', { text: 'b' })
		await wait(AUTOSAVE_DELAY)
		expect(put).toHaveBeenCalledTimes(1)
		store.undo()
		await wait(AUTOSAVE_DELAY * 10)
		expect(put).toHaveBeenCalledTimes(1)
		expect(store.isDirty).toBe(true)
		expect(await store.savePage()).toBe(true)
		expect(put).toHaveBeenCalledTimes(2)
	})

	it('undo during the wait starts it again; back at the saved copy nothing is sent', async () => {
		store.updateBlockAttributes('h', { text: 'b' })
		store.updateBlockAttributes('h', { text: 'c' })
		await wait(AUTOSAVE_DELAY - 1)
		store.undo()
		await wait(AUTOSAVE_DELAY - 1)
		expect(put).not.toHaveBeenCalled()
		store.undo()
		await wait(AUTOSAVE_DELAY * 2)
		expect(store.isDirty).toBe(false)
		expect(put).not.toHaveBeenCalled()
	})

	it('an emptied title holds the autosave back, undoing it starts the wait again', async () => {
		store.updateBlockAttributes('h', { text: 'b' })
		usePageText('title').value.value = ''
		await wait(AUTOSAVE_DELAY * 2)
		expect(put).not.toHaveBeenCalled()
		store.undo()
		await wait(AUTOSAVE_DELAY)
		expect(put).toHaveBeenCalledTimes(1)
		expect(store.isDirty).toBe(false)
	})

	it('title and meta wait like every other change', async () => {
		usePageText('title').value.value = 'New title'
		await wait(AUTOSAVE_DELAY - 1)
		usePageText('metaTitle').value.value = 'Meta'
		await wait(AUTOSAVE_DELAY - 1)
		expect(put).not.toHaveBeenCalled()
		await wait(1)
		expect(put).toHaveBeenCalledOnce()
		expect(put.mock.lastCall![0].body).toMatchObject({ title: 'New title', metaTitle: 'Meta' })
	})

	it('a failed save says so, keeps the edits and is not repeated until the next change', async () => {
		put.mockRejectedValue(new ApiError('Network error', 0))
		store.updateBlockAttributes('h', { text: 'b' })
		await wait(AUTOSAVE_DELAY * 10)
		expect(put).toHaveBeenCalledOnce()
		expect(store.errorMessage).toBe('Network error')
		expect(await store.savePage()).toBe(false)
		expect(store.isDirty).toBe(true)
		put.mockResolvedValue({ data: page } as never)
		store.updateBlockAttributes('h', { text: 'c' })
		await wait(AUTOSAVE_DELAY)
		expect(store.isDirty).toBe(false)
		expect(store.errorMessage).toBeNull()
	})

	it('a save that works leaves other errors alone', async () => {
		store.updateBlockAttributes('h', { text: 'b' })
		store.errorMessage = 'Translation failed'
		expect(await store.savePage()).toBe(true)
		expect(store.errorMessage).toBe('Translation failed')
	})

	it('a save asked for during another one waits for both', async () => {
		let answer!: (value: never) => void
		put.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)) as never)
		store.updateBlockAttributes('h', { text: 'b' })
		void store.savePage()
		store.updateBlockAttributes('h', { text: 'c' })
		const leaving = store.savePage()
		answer({ data: page } as never)
		expect(await leaving).toBe(true)
		expect(put).toHaveBeenCalledTimes(2)
	})

	it('tags changed during a tag save: the last ones are sent, also after leaving the page', async () => {
		let answer!: () => void
		put.mockReturnValueOnce(new Promise((resolve) => (answer = () => resolve({ data: page } as never))) as never)
		void store.updateTags(['a'])
		void store.updateTags(['a', 'b'])
		void store.updateTags(['b'])
		store.closePage()
		answer()
		await wait(0)
		expect(put.mock.calls.map(([options]) => options)).toEqual([
			{ path: { id: 'p1' }, body: { tags: ['a'] } },
			{ path: { id: 'p1' }, body: { tags: ['b'] } },
		])
	})
})
