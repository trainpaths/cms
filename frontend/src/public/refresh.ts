import type { Pinia } from 'pinia'
import { getApiPublicState } from '../api/sdk.gen'
import { usePublicMenusStore } from '../stores/menus'
import { useSiteConfigStore } from '../stores/siteConfig'
import { usePublicPostsStore } from '../stores/posts'
import { usePublicPageStore } from './store'

/**
 * Stored HTML older than a menu/site config/post change (`data-refresh`): main menu, site config and posts in one
 * call, seeded into the stores header, footer and post lists read. Keeps what the page was rendered with on failure. Never throws.
 */
export async function refreshSurroundings(pinia: Pinia): Promise<void> {
	try {
		const { data } = await getApiPublicState({ query: { lang: usePublicPageStore(pinia).lang } })
		usePublicMenusStore(pinia).menus.main = data.menu ?? null
		useSiteConfigStore(pinia).set(data.config)
		usePublicPostsStore(pinia).set(data.posts)
	} catch {
		// keep what the page was rendered with
	}
}
