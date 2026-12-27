import type { PublicMenu, PublicPage, PublicPostSummary, SiteConfig } from '../lib/web-editor'

/**
 * Everything one public page renders from. The API builds it (render worker → renderer `POST /render`),
 * the server render embeds it as `#__STATE__`, and the client hydrates from it.
 */
export interface PublicState {
	/** Requested slug (`home` for `/`); a customer screen's path without the slash (`login`, `user/profile`). */
	slug: string
	/** null → the customer screen (`screens/`) of a screen slug, else the not-found page. */
	page: PublicPage | null
	/** The `main` menu. */
	menu: PublicMenu | null
	config: SiteConfig | null
	/**
	 * Every published post, newest first (post lists filter it). Always there to render from; embedded only in pages that
	 * show posts, else null and loaded when needed (`stores/posts.ts`).
	 */
	posts: PublicPostSummary[] | null
	/** Absolute site origin for canonical/OG URLs, e.g. `https://example.com` (no trailing slash). */
	baseUrl: string
	/** Language code it renders in (`de`); URL prefix unless the default. */
	lang: string
}

/** Public path of a slug: `home` lives at `/`. */
export const pathOf = (slug: string) => (slug === 'home' ? '/' : `/${slug}`)
