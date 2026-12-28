import { describe, expect, it } from 'vitest'
import { filterPosts, parseTags, postDate, postLink } from './posts'
import type { PublicPostSummary } from './web-editor/core/types'

const post = (slug: string, tags: string[]): PublicPostSummary => ({
	title: slug,
	slug,
	hero: null,
	description: '',
	tags,
	publishedAt: null,
})

describe('posts helpers', () => {
	it('parseTags: commas or spaces, normalized, deduplicated', () => {
		expect(parseTags(' News, events  news ')).toEqual(['news', 'events'])
		expect(parseTags(undefined)).toEqual([])
	})

	it('filterPosts: any of the tags, order kept, limit', () => {
		const posts = [post('a', ['news']), post('b', ['x']), post('c', ['events', 'news'])]
		expect(filterPosts(posts).map((p) => p.slug)).toEqual(['a', 'b', 'c'])
		expect(filterPosts(posts, { tags: ['NEWS'] }).map((p) => p.slug)).toEqual(['a', 'c'])
		expect(filterPosts(posts, { tags: ['news'], limit: 1 }).map((p) => p.slug)).toEqual(['a'])
		expect(filterPosts(posts, { limit: 0 })).toHaveLength(3)
	})

	it('postLink: the page of a post, the website of an external one', () => {
		expect(postLink(post('a', []))).toEqual({
			is: 'RouterLink',
			attrs: { to: { name: 'public-page', params: { slug: 'a' } } },
		})
		expect(postLink({ slug: 'external-b', externalUrl: 'https://example.com/b' })).toEqual({
			is: 'a',
			attrs: { href: 'https://example.com/b', target: '_blank', rel: 'noopener' },
		})
	})

	it('postDate: UTC, in the given language', () => {
		expect(postDate('2026-03-01T23:30:00Z', 'de-CH')).toBe('1. März 2026')
		expect(postDate(null, 'en')).toBe('')
	})
})
