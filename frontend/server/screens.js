/**
 * Customer screens of the public site (auth + account pages): rendered by the public app like pages, stored by the
 * API next to the not-found page, only with public auth on; the newsletter's with the newsletter. Entries = the screen's `PublicState.slug` (path without
 * the leading slash). Mirrors `PublicScreens` in `api-backend/Services/Rendering/PublicScreens.cs`. Plain JS:
 * dev-ssr.js reads it too.
 */
export const SCREEN_SLUGS = [
	'login',
	'register',
	'forgot-password',
	'reset-password',
	'verify-email',
	'user/profile',
	'user/password',
	'newsletter-confirm',
	'newsletter-unsubscribe',
]

/**
 * Whether the site has the screen: the newsletter's need the newsletter, the others customer accounts.
 * @param {string} slug
 * @param {{ publicAuth?: boolean, newsletter?: boolean } | null} instance `/api/public/instance`
 */
export const screenIsOn = (slug, instance) =>
	!!(slug.startsWith('newsletter-') ? instance?.newsletter : instance?.publicAuth)
