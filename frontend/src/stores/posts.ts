import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import type { PublicPostSummary } from '../lib/web-editor/core/types'
import { getApiPublicPosts } from '../api/sdk.gen'

/**
 * Published posts, newest first: what post lists (the `posts` block, instance blocks) render from. The public app
 * seeds it from its state (render, shell, `data-refresh`); a page that shows no posts comes without them, then they load
 * when something reads them. The admin (editor canvas, preview) loads it on demand and marks it stale whenever a page
 * opens (`invalidate`), so posts published since show without a reload.
 */
export const usePublicPostsStore = defineStore('publicPosts', () => {
	const list = ref<PublicPostSummary[]>([])
	const loaded = ref(false)
	let pending: Promise<void> | null = null
	/** Language of the public app; the admin has none (default language). */
	let appLang: string | undefined
	let read = false

	const posts = computed(() => {
		read = true
		if (appLang && !loaded.value) void ensure()
		return list.value
	})
	/** Something rendered so far showed posts: the server render embeds them only then. */
	const wasRead = () => read

	function set(value: PublicPostSummary[]): void {
		list.value = value
		loaded.value = true
	}

	/** Public app: the posts its state came with, null = none embedded. */
	function seed(value: PublicPostSummary[] | null, lang: string): void {
		appLang = lang
		if (value) set(value)
	}

	/** Loads unless loaded and not stale. Never throws: no posts on failure. */
	function ensure(lang = appLang): Promise<void> {
		if (loaded.value) return Promise.resolve()
		pending ??= getApiPublicPosts({ query: { lang } })
			.then(({ data }) => set(data))
			.catch(() => undefined)
			.finally(() => (pending = null))
		return pending
	}

	/** Next `ensure()` refetches; the current list stays until then (no flicker). */
	function invalidate(): void {
		loaded.value = false
	}

	return { posts, loaded, wasRead, set, seed, ensure, invalidate }
})
