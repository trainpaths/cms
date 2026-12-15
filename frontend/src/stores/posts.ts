import { ref } from 'vue'
import { defineStore } from 'pinia'
import type { PublicPostSummary } from '../lib/web-editor/core/types'
import { getApiPublicPosts } from '../api/sdk.gen'

/**
 * Published posts, newest first: what post lists (the `posts` block, instance blocks) render from. The public app
 * seeds it from its state (render, shell, `data-refresh`); the admin (editor canvas, preview) loads it on demand.
 */
export const usePublicPostsStore = defineStore('publicPosts', () => {
	const posts = ref<PublicPostSummary[]>([])
	const loaded = ref(false)
	let pending: Promise<void> | null = null

	function set(list: PublicPostSummary[]): void {
		posts.value = list
		loaded.value = true
	}

	/** Loads once (admin); the public app is seeded. Never throws: no posts on failure. */
	function ensure(lang?: string): Promise<void> {
		if (loaded.value) return Promise.resolve()
		pending ??= getApiPublicPosts({ query: { lang } })
			.then(({ data }) => set(data))
			.catch(() => undefined)
			.finally(() => (pending = null))
		return pending
	}

	return { posts, loaded, set, ensure }
})
