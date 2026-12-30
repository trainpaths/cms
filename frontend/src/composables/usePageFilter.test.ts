import { describe, expect, it } from 'vitest'
import type { PageSummary } from '../lib/web-editor'
import { usePageFilter, type PageStatusFilter } from './usePageFilter'

const post = (title: string, status: 'published' | 'draft', externalUrl: string | null = null) =>
	({ title, slug: title, status, externalUrl, tags: [], updatedAt: '2026-12-30T00:00:00Z' }) as unknown as PageSummary

const posts = [
	post('own', 'published'),
	post('own-draft', 'draft'),
	post('ext', 'published', 'https://external.example'),
	post('ext-draft', 'draft', 'https://external.example'),
]

describe('usePageFilter: status', () => {
	it.each<[PageStatusFilter[], string[]]>([
		[
			['published', 'draft', 'external'],
			['own', 'own-draft', 'ext', 'ext-draft'],
		],
		[
			['published', 'draft'],
			['own', 'own-draft'],
		],
		[
			['published', 'external'],
			['own', 'ext'],
		],
		[
			['draft', 'external'],
			['own-draft', 'ext-draft'],
		],
		[['published'], ['own']],
		[['external'], ['ext', 'ext-draft']],
		[[], []],
	])('%j', (checked, titles) => {
		const { status, filtered } = usePageFilter(posts)
		status.value = checked
		expect(filtered.value.map((p) => p.title)).toEqual(titles)
	})

	it('all checked by default and after a reset', () => {
		const { status, active, reset } = usePageFilter(posts)
		expect(active.value).toBe(false)
		status.value = ['external']
		expect(active.value).toBe(true)
		reset()
		expect(active.value).toBe(false)
	})
})
