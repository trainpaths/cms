import { ref } from 'vue'
import { defineStore } from 'pinia'
import type { PublicPage } from '../lib/web-editor'
import { getApiPublicPagesBySlug } from '../api/sdk.gen'
import { DEFAULT_LANGUAGE } from '../i18n/languages'

/** Current public page (in the app's language). Seeded from the embedded state; client navigation (`router.ts`) sets the next one. */
export const usePublicPageStore = defineStore('publicPage', () => {
	const slug = ref('')
	const page = ref<PublicPage | null>(null)
	const lang = ref(DEFAULT_LANGUAGE.code)

	function set(nextSlug: string, next: PublicPage | null, nextLang?: string): void {
		slug.value = nextSlug
		page.value = next
		if (nextLang) lang.value = nextLang
	}

	/** Another page, not shown yet. null: it doesn't exist (or the request failed), the caller hands over to the server. */
	async function fetchPage(nextSlug: string): Promise<PublicPage | null> {
		try {
			return (await getApiPublicPagesBySlug({ path: { slug: nextSlug }, query: { lang: lang.value } })).data
		} catch {
			return null
		}
	}

	return { slug, page, lang, set, fetchPage }
})
