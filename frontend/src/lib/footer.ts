import type { MediaRef, PageFooter, PageKind, SiteConfig } from './web-editor/core/types'

// Which footer a page shows, and with what content. Pure: server-rendered, no window/document.

/** The page fields the footer depends on (a public page, the draft in the preview; null = no page, e.g. 404). */
export interface FooterPage {
	kind?: PageKind
	footer?: PageFooter | null
	media?: MediaRef[]
}

/**
 * What `SiteFooter` renders: `variant` = a footer key of the instance config (`footer.variants`), `values` = its fields (the
 * page's override, else the site-wide value; empty ones absent), `media` = the image fields' media by field key.
 */
export interface ResolvedFooter {
	variant: string
	values: Record<string, string>
	media: Record<string, MediaRef>
}

/** Fallback before the site config loads / without footers: the core footer. */
export const DEFAULT_FOOTER = 'default'

/**
 * The page's own variant, else the site's default for its kind (pages / posts); values: the site-wide ones of that
 * variant with the page's filled overrides on top.
 */
export function resolveFooter(page: FooterPage | null | undefined, config: SiteConfig | null): ResolvedFooter {
	const defaults = config?.footer
	const kindDefault = page?.kind === 'post' ? defaults?.posts : defaults?.pages
	const variant = page?.footer?.variant || kindDefault || DEFAULT_FOOTER
	const values: Record<string, string> = { ...defaults?.values[variant] }
	for (const [key, value] of Object.entries(page?.footer?.values[variant] ?? {})) {
		if (value) values[key] = value
	}
	const known = new Map([...(defaults?.media ?? []), ...(page?.media ?? [])].map((m) => [m.id, m]))
	const media: Record<string, MediaRef> = {}
	for (const [key, value] of Object.entries(values)) {
		const ref = known.get(value)
		if (ref) media[key] = ref
	}
	return { variant, values, media }
}
