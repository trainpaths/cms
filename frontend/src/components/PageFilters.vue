<script setup lang="ts">
import { computed } from 'vue'
import { Button, Checkbox, Icon, Input, Popover, Select } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import type { PageSort, PageStatusFilter } from '../composables/usePageFilter'

/**
 * Search + tag + sort controls for page lists (pages admin, menu page picker). State: `usePageFilter`.
 * The status checkboxes show only when `v-model:status` is bound (pages admin; the picker lists published pages only),
 * "External" among them only with `external` (posts list).
 */
const props = defineProps<{ tags: string[]; compact?: boolean; external?: boolean }>()
const search = defineModel<string>('search', { required: true })
const tag = defineModel<string>('tag', { required: true })
const sort = defineModel<PageSort>('sort', { required: true })
const status = defineModel<PageStatusFilter[]>('status')

// '' = no tag filter, a real option (Select's placeholder is unselectable)
const { t } = useI18n()
const tagOptions = computed(() => [{ value: '', label: t('admin.filters.allTags') }, ...props.tags])
const statusOptions = computed<{ value: PageStatusFilter; label: string }[]>(() => [
	{ value: 'published', label: t('admin.status.published') },
	{ value: 'draft', label: t('admin.filters.notPublished') },
	...(props.external ? [{ value: 'external' as const, label: t('admin.posts.external') }] : []),
])
const statusLabel = computed(() => {
	const checked = statusOptions.value.filter((o) => status.value?.includes(o.value))
	if (checked.length === statusOptions.value.length) return t('admin.filters.allStatuses')
	return checked.map((o) => o.label).join(', ') || t('admin.filters.noStatus')
})
</script>

<template>
	<div
		class="flex gap-8"
		:class="compact ? 'flex-col' : 'flex-wrap items-center'"
		data-testid="page-filters"
	>
		<Input
			v-model="search"
			type="search"
			class="min-w-0"
			:class="compact ? 'w-full' : 'min-w-160 flex-1'"
			:placeholder="$t('admin.filters.searchPlaceholder')"
			:aria-label="$t('admin.filters.search')"
			data-testid="page-filter-search"
		/>
		<div class="flex gap-8">
			<Select
				v-model="tag"
				:options="tagOptions"
				class="min-w-0 flex-1"
				:class="{ 'min-w-110 sm:min-w-160': !compact }"
				:aria-label="$t('admin.filters.byTag')"
				data-testid="page-filter-tag"
			/>
			<!-- fixed width: label follows the choice, row must not move. grid: popover's root fills it, long labels truncate -->
			<div
				v-if="status !== undefined"
				class="grid grid-cols-1"
				:class="compact ? 'min-w-0 flex-1' : 'w-130 shrink-0 sm:w-180'"
			>
				<Popover
					:label="$t('admin.filters.byStatus')"
					class="flex min-w-full flex-col gap-8 whitespace-nowrap"
				>
					<template #trigger="{ props: trigger }">
						<!-- looks like the tag Select next to it -->
						<button
							type="button"
							v-bind="trigger"
							class="relative w-full cursor-pointer rounded-md border border-gray-300 bg-white py-6 pr-32 pl-12 text-left font-sans text-sm text-black outline-hidden focus:border-accent-dark focus:ring-1 focus:ring-accent-dark"
							:aria-label="`${$t('admin.filters.byStatus')}: ${statusLabel}`"
							data-testid="page-filter-status"
						>
							<span class="block truncate">{{ statusLabel }}</span>
							<Icon
								name="chevron"
								:rotate="270"
								class="pointer-events-none absolute top-1/2 right-10 -translate-y-1/2 text-black/50"
							/>
						</button>
					</template>
					<Checkbox
						v-for="option in statusOptions"
						:key="option.value"
						:model-value="status"
						:value="option.value"
						:label="option.label"
						:data-testid="`page-filter-status-${option.value}`"
						@update:model-value="status = $event as PageStatusFilter[]"
					/>
				</Popover>
			</div>
			<!-- sort by updatedAt: clock + arrow, down = newest first, up = oldest first -->
			<Button
				variant="outline"
				square
				class="shrink-0"
				:title="sort === 'updated-desc' ? $t('admin.filters.newestFirst') : $t('admin.filters.oldestFirst')"
				:aria-label="
					sort === 'updated-desc' ? $t('admin.filters.sortedNewest') : $t('admin.filters.sortedOldest')
				"
				:data-sort="sort"
				data-testid="page-filter-sort"
				@click="sort = sort === 'updated-desc' ? 'updated-asc' : 'updated-desc'"
			>
				<svg
					xmlns="http://www.w3.org/2000/svg"
					width="20"
					height="20"
					viewBox="0 0 24 24"
					fill="none"
					stroke="currentColor"
					stroke-width="2"
					stroke-linecap="round"
					stroke-linejoin="round"
					aria-hidden="true"
				>
					<circle
						cx="9"
						cy="12"
						r="7"
					/>
					<path d="M9 8v4l2.5 2" />
					<path
						v-if="sort === 'updated-desc'"
						d="M20 5v14m-3-3 3 3 3-3"
					/>
					<path
						v-else
						d="M20 19V5m-3 3 3-3 3 3"
					/>
				</svg>
			</Button>
		</div>
	</div>
</template>
