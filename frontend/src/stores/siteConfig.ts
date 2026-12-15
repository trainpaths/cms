import { ref } from 'vue'
import { defineStore } from 'pinia'
import type { SiteConfig } from '../lib/web-editor/core/types'
import { getApiPublicSiteConfig } from '../api/sdk.gen'
import { useMediaStore } from './media'

/**
 * Public site config (footer, favicon). Loaded once per session; the admin form pushes its saved
 * state via `set` so the preview reflects it without a reload. Its footer images go into the media cache (page
 * settings show the site-wide ones).
 */
export const useSiteConfigStore = defineStore('siteConfig', () => {
	const config = ref<SiteConfig | null>(null)

	function apply(value: SiteConfig): SiteConfig {
		useMediaStore().seed(value.footer?.media ?? [])
		return (config.value = value)
	}
	let pending: Promise<SiteConfig | null> | null = null

	/** Never throws: without a config the public site just has no footer / uses the CMS icon. */
	function load(): Promise<SiteConfig | null> {
		if (config.value) return Promise.resolve(config.value)
		pending ??= getApiPublicSiteConfig()
			.then(({ data }) => apply(data))
			.catch(() => null)
			.finally(() => (pending = null))
		return pending
	}

	/** Refetches the config (stored HTML older than a config change); keeps the current one on failure. Never throws. */
	async function refresh(): Promise<void> {
		try {
			const { data } = await getApiPublicSiteConfig()
			apply(data)
		} catch {
			// keep what the page was rendered with
		}
	}

	function set(value: SiteConfig): void {
		apply(value)
	}

	return { config, load, refresh, set }
})
