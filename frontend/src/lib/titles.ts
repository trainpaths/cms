import { firmName } from './siteConfig'
import type { PublicPage, SiteConfig } from './web-editor/core/types'

// Title rules of public pages in one place: <title> (server render, client navigation, the editor's preview of it),
// og:title and the invisible h1. Pure functions, no window/document.

declare const __CMS_TITLE_SEPARATOR__: string | undefined

/** Between page title and firm name (`cms.config.json` `site.titleSeparator`, read at build time by `cms()`). */
const SEPARATOR = typeof __CMS_TITLE_SEPARATOR__ === 'undefined' ? '|' : __CMS_TITLE_SEPARATOR__

/** What the title rules need of a page. */
export type TitledPage = Pick<PublicPage, 'slug' | 'title'> & { metaTitle?: string }

const withFirm = (title: string, firm: string) => (firm ? `${title} ${SEPARATOR} ${firm}` : title)

/** "Our team | ACME" → "Our team" for firm name ACME: owners type it into the meta title, every title gets it anyway. */
export function withoutFirm(title: string, firm: string): string {
	const trimmed = title.trim()
	if (!firm || !trimmed.toLowerCase().endsWith(firm.toLowerCase())) return trimmed
	const words = trimmed.slice(0, -firm.length).trimEnd().split(/\s+/)
	// only after a separator of its own: "Welcome to ACME" stays
	const separator = words.pop()!
	if (!words.length || !['|', '-', '–', '—', '·', SEPARATOR].includes(separator)) return trimmed
	return words.join(' ')
}

/** The page's own title for search engines: meta title, else page title; home without a meta title: '' (the firm name says more than "Home"). */
function ownTitle(page: TitledPage, firm: string): string {
	return withoutFirm(page.metaTitle ?? '', firm) || (page.slug === 'home' && firm ? '' : page.title)
}

/**
 * Document title: "{meta title, else page title} | {firm name}"; home without a meta title: the firm name alone.
 * No firm name: the title alone. No page: `notFound` (translated "Page not found").
 */
export function documentTitle(page: TitledPage | null, config: SiteConfig | null, notFound = 'Page not found'): string {
	const firm = firmName(config)
	const title = page ? ownTitle(page, firm) : notFound
	return title ? withFirm(title, firm) : firm
}

/** Document title of a customer screen: "{screen title} | {firm name}". */
export const screenTitle = (title: string, config: SiteConfig | null): string => withFirm(title, firmName(config))

/**
 * Main heading (h1) of a page that shows none itself, also its og:title: the document title without the firm name;
 * home without a meta title: the firm name.
 */
export function mainHeading(page: TitledPage, config: SiteConfig | null): string {
	const firm = firmName(config)
	return ownTitle(page, firm) || firm
}
