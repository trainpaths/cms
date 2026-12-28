import type { PublicPostSummary } from './web-editor/core/types'
import { safeHref } from './web-editor/core/links'

/** Tags typed into a setting ("news, events" or "news events"): normalized like stored tags, deduplicated. */
export function parseTags(value: unknown): string[] {
	return [
		...new Set(
			String(value ?? '')
				.split(/[\s,]+/)
				.map((tag) => tag.trim().toLowerCase())
				.filter(Boolean),
		),
	]
}

/**
 * Posts with any of `tags` (none = all), at most `limit` (0/undefined = all), order kept (newest first). Tags are
 * compared normalized, so a setting can be typed in any case.
 */
export function filterPosts(
	posts: PublicPostSummary[],
	{ tags = [], limit }: { tags?: string[]; limit?: number } = {},
): PublicPostSummary[] {
	const wanted = new Set(tags.map((tag) => tag.trim().toLowerCase()).filter(Boolean))
	const matching = wanted.size ? posts.filter((post) => post.tags.some((tag) => wanted.has(tag))) : posts
	return limit && limit > 0 ? matching.slice(0, limit) : matching
}

/**
 * Where a post's card leads, for `<component :is="link.is" v-bind="link.attrs">`: its page, or for an external post the
 * other website in a new tab.
 */
export function postLink(post: Pick<PublicPostSummary, 'slug' | 'externalUrl'>) {
	return post.externalUrl
		? { is: 'a', attrs: { href: safeHref(post.externalUrl), target: '_blank', rel: 'noopener' } }
		: { is: 'RouterLink', attrs: { to: { name: 'public-page', params: { slug: post.slug } } } }
}

/** Published date as the site shows it, in UTC: server render and hydration agree whatever the visitor's zone. */
export function postDate(value: string | null | undefined, tag: string): string {
	return value
		? new Date(value).toLocaleDateString(tag, { year: 'numeric', month: 'long', day: 'numeric', timeZone: 'UTC' })
		: ''
}
