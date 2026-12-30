import { computed, ref, toValue, type MaybeRefOrGetter } from 'vue'
import type { PageSummary } from '../lib/web-editor'

export type PageSort = 'updated-desc' | 'updated-asc'
export const PAGE_STATUS_FILTERS = ['published', 'draft', 'external'] as const
/** `external`: external posts (posts list only) */
export type PageStatusFilter = (typeof PAGE_STATUS_FILTERS)[number]

/** Search (title/slug), tag + status filters and updatedAt sort over a page list; state for `PageFilters.vue`. */
export function usePageFilter(pages: MaybeRefOrGetter<PageSummary[]>) {
	const search = ref('')
	const tag = ref('')
	const status = ref<PageStatusFilter[]>([...PAGE_STATUS_FILTERS])
	const sort = ref<PageSort>('updated-desc')

	const active = computed(
		() => !!search.value.trim() || !!tag.value || status.value.length < PAGE_STATUS_FILTERS.length,
	)

	function matchesStatus(page: PageSummary) {
		const checked = status.value
		if (!page.externalUrl) return checked.includes(page.status)
		if (!checked.includes('external')) return false
		// only "external" checked: all of them, else their own status counts too
		return checked.length === 1 || checked.includes(page.status)
	}

	const filtered = computed(() => {
		const query = search.value.trim().toLowerCase()
		const dir = sort.value === 'updated-desc' ? -1 : 1
		return toValue(pages)
			.filter((p) => !tag.value || p.tags.includes(tag.value))
			.filter(matchesStatus)
			.filter((p) => !query || p.title.toLowerCase().includes(query) || p.slug.includes(query))
			.sort((a, b) => dir * a.updatedAt.localeCompare(b.updatedAt))
	})

	function reset() {
		search.value = ''
		tag.value = ''
		status.value = [...PAGE_STATUS_FILTERS]
	}

	return { search, tag, status, sort, active, filtered, reset }
}
