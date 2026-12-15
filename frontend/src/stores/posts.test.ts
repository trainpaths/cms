import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { getApiPublicPosts } from '../api/sdk.gen'
import { usePublicPostsStore } from './posts'

vi.mock('../api/sdk.gen', () => ({ getApiPublicPosts: vi.fn() }))

const post = (slug: string) => ({ title: slug, slug, hero: null, description: '', tags: [], publishedAt: null })

describe('public posts store', () => {
	beforeEach(() => {
		setActivePinia(createPinia())
		vi.mocked(getApiPublicPosts).mockReset()
	})

	it('loads once, and again after invalidate, keeping the old list until then', async () => {
		vi.mocked(getApiPublicPosts)
			.mockResolvedValueOnce({ data: [post('a')] } as never)
			.mockResolvedValueOnce({ data: [post('b'), post('a')] } as never)
		const store = usePublicPostsStore()

		await store.ensure()
		await store.ensure()
		expect(getApiPublicPosts).toHaveBeenCalledTimes(1)
		expect(store.posts.map((p) => p.slug)).toEqual(['a'])

		store.invalidate()
		expect(store.posts.map((p) => p.slug)).toEqual(['a'])
		await store.ensure()
		expect(getApiPublicPosts).toHaveBeenCalledTimes(2)
		expect(store.posts.map((p) => p.slug)).toEqual(['b', 'a'])
	})
})
