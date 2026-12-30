<script setup lang="ts">
import { computed, ref, onBeforeUnmount, onMounted } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { useFormat } from '../../i18n'
import { Badge, Button, EmptyState, Icon, Input, Loading, useConfirm, useToast } from '@trainpaths/nb-ui'
import {
	deleteApiPagesById,
	getApiPagesById,
	postApiPages,
	postApiPagesByIdDuplicate,
	postApiPagesImport,
} from '../../api/sdk.gen'
import ErrorBanner from '../../components/ErrorBanner.vue'
import { errorMessage as describe, type PageKind, type PageSummary } from '../../lib/web-editor'
import { usePagesStore } from '../../stores/pages'
import { useTagsStore } from '../../stores/tags'
import { useInstanceStore } from '../../stores/instance'
import { usePageFilter } from '../../composables/usePageFilter'
import PageFilters from '../../components/PageFilters.vue'
import PageEditDialog from '../../components/PageEditDialog.vue'
import ExternalPostDialog from '../../components/ExternalPostDialog.vue'
import { PageExportError, pageExportFileName, parsePageExport, toPageExport } from '../../lib/pageExport'
import { saveJson } from '../../lib/download'
import { linkHost } from '../../lib/externalLink'
import { textBlock } from '../../lib/textBlock'
import ActionMenu, { type ActionItem } from '../../components/ActionMenu.vue'

/** `post`: the posts list (same rows and actions, pages of kind post; "+ New Post" creates one). */
const props = withDefaults(defineProps<{ kind?: PageKind }>(), { kind: 'page' })

const router = useRouter()
const { t } = useI18n()
// list-specific wording: admin.posts.* on the posts list, admin.pages.* else
const label = (key: string, named?: Record<string, unknown>) =>
	t(`admin.${props.kind === 'post' ? 'posts' : 'pages'}.${key}`, named ?? {})
const format = useFormat()

// cached list renders at once; load() refreshes it in the background
const pages = usePagesStore()
const instance = useInstanceStore()
const errorMessage = ref<string | null>(null)
const newPageTitle = ref('')
const showNewPageInput = ref(false)
const tagsStore = useTagsStore()
// "editable": false in cms.config.json: rendered by its template only, nothing to edit
const ownItems = computed(() => pages.items.filter((p) => p.editable && (p.kind ?? 'page') === props.kind))
const { search, tag, status, sort, active: filtering, filtered, reset } = usePageFilter(() => ownItems.value)
const editing = ref<PageSummary | null>(null)
const addingExternal = ref(false)
const { confirm } = useConfirm()
const { toast } = useToast()
const importInput = ref<HTMLInputElement | null>(null)
const importing = ref(false)

onMounted(async () => {
	tagsStore.load()
	try {
		await pages.load()
	} catch {
		errorMessage.value = t('admin.pages.loadFailed')
	}
})

async function handleCreatePage() {
	const title = newPageTitle.value.trim()
	if (!title) return
	try {
		// a post opens with a text to write in, unless the instance excludes the block
		const blocks = props.kind === 'post' && instance.isOffered('paragraph') ? [textBlock()] : []
		const { data: page } = await postApiPages({ body: { title, kind: props.kind, blocks } })
		pages.add(page)
		await router.push({ name: 'admin-page-editor', params: { id: page.id } })
	} catch (err: unknown) {
		errorMessage.value = describe(err, t('admin.pages.createFailed'))
	}
}

function openLabel(page: PageSummary): string {
	if (page.externalUrl) return t('admin.posts.openLink')
	return t(page.status === 'published' ? 'admin.pages.view' : 'admin.pages.previewDraft')
}

// drafts have no public URL: open the staff preview instead
function viewHref(page: PageSummary): string {
	if (page.externalUrl) return page.externalUrl
	return page.status === 'published'
		? router.resolve({ name: 'public-page', params: { slug: page.slug } }).href
		: router.resolve({ name: 'admin-page-preview', params: { id: page.id } }).href
}

// always a new draft, never overwrites (slug deduplicated by the API)
async function handleImportFile(event: Event) {
	const input = event.target as HTMLInputElement
	const file = input.files?.[0]
	input.value = '' // same file can be picked again
	if (!file) return
	importing.value = true
	try {
		const body = parsePageExport(await file.text())
		const { data } = await postApiPagesImport({ body })
		const missing = data.missingMediaIds.length
		toast({
			message: missing
				? t('admin.pages.importedMissing', { slug: data.page.slug, count: missing }, missing)
				: t('admin.pages.imported', { slug: data.page.slug }),
			type: missing ? 'warning' : 'success',
		})
		if (data.page.externalUrl) {
			editing.value = pages.add(data.page)
			tagsStore.refresh()
			return
		}
		// leave first: updating the caches re-renders the whole list (slow with thousands of pages)
		await router.push({ name: 'admin-page-editor', params: { id: data.page.id } })
		pages.add(data.page)
		tagsStore.refresh()
	} catch (err: unknown) {
		errorMessage.value = err instanceof PageExportError ? t(err.key) : describe(err, t('admin.pages.importFailed'))
	} finally {
		importing.value = false
	}
}

// the saved page, fetched fresh (the list only has summaries)
async function handleExportPage(page: PageSummary) {
	try {
		const { data } = await getApiPagesById({ path: { id: page.id } })
		pages.remember(data)
		saveJson(toPageExport(data), pageExportFileName(data.slug))
	} catch (err: unknown) {
		errorMessage.value = describe(err, t('admin.pages.exportFailed'))
	}
}

// a draft copy made by the API ("<title> (copy)", slug -2, -3…; no blocks round trip); stays on the list
async function handleDuplicatePage(page: PageSummary) {
	try {
		const { data } = await postApiPagesByIdDuplicate({ path: { id: page.id } })
		pages.add(data)
		tagsStore.refresh()
		toast({ message: t('admin.pages.duplicated', { slug: data.slug }), type: 'success' })
	} catch (err: unknown) {
		errorMessage.value = describe(err, t('admin.pages.duplicateFailed'))
	}
}

// hover intent: only a pointer resting on a row prefetches its detail, sweeping over the list fetches nothing
let hoverTimer: ReturnType<typeof setTimeout> | undefined
function hoverStart(page: PageSummary) {
	clearTimeout(hoverTimer)
	hoverTimer = setTimeout(() => prefetch(page), 150)
}
// for the editor; an external post's modal loads the post itself
function prefetch(page: PageSummary) {
	if (!page.externalUrl) pages.prefetch(page.id)
}
function hoverEnd() {
	clearTimeout(hoverTimer)
}
onBeforeUnmount(hoverEnd)

function rowActions(page: PageSummary): ActionItem[] {
	return [
		{ label: t('common.edit'), icon: 'edit', testId: 'page-edit', onSelect: () => (editing.value = page) },
		{
			label: t('admin.pages.duplicate'),
			icon: 'duplicate',
			testId: 'page-duplicate',
			onSelect: () => handleDuplicatePage(page),
		},
		{
			label: t('admin.pages.export'),
			icon: 'download',
			testId: 'page-export',
			onSelect: () => handleExportPage(page),
		},
		{
			label: t('common.delete'),
			icon: 'trash',
			danger: true,
			disabled: page.locked,
			title: page.locked ? t('admin.pages.lockedDelete') : undefined,
			testId: 'page-delete',
			onSelect: () => handleDeletePage(page),
		},
	]
}

async function handleDeletePage(page: PageSummary) {
	const ok = await confirm({
		title: t('admin.pages.deleteTitle', { title: page.title }),
		message: t('common.cannotUndo'),
		confirmText: t('common.delete'),
		cancelText: t('common.cancel'),
		danger: true,
	})
	if (!ok) return
	try {
		await deleteApiPagesById({ path: { id: page.id } })
		pages.forget(page.id)
		tagsStore.refresh()
	} catch {
		errorMessage.value = t('admin.pages.deleteFailed')
	}
}
</script>

<template>
	<ErrorBanner
		:message="errorMessage"
		floating
		@dismiss="errorMessage = null"
	/>

	<div class="mx-auto max-w-3xl px-16 py-24 font-sans">
		<h1 class="m-0 text-2xl text-gray-900">{{ $t(kind === 'post' ? 'admin.nav.posts' : 'admin.nav.pages') }}</h1>
		<div>
			<div class="mb-12 flex items-center justify-between">
				<h2 class="mb-0 text-lg">{{ label('all') }}</h2>
				<div class="flex flex-wrap justify-end gap-8">
					<Button
						v-if="kind === 'post'"
						variant="outline"
						bg="primary"
						data-testid="external-post-new"
						@click="addingExternal = true"
					>
						{{ $t('admin.posts.newExternal') }}
					</Button>
					<Button
						bg="primary"
						@click="showNewPageInput = true"
					>
						{{ label('new') }}
					</Button>
				</div>
			</div>
			<div
				v-if="showNewPageInput"
				class="mb-12 flex gap-8"
			>
				<Button
					variant="outline"
					text="primary"
					border="primary"
					class="gap-6"
					:title="$t('admin.pages.importHint')"
					:aria-label="$t('admin.pages.importLabel')"
					:loading="importing"
					data-testid="page-import"
					@click="importInput?.click()"
				>
					<Icon name="upload" />
					<span class="hidden sm:inline">{{ $t('admin.pages.import') }}</span>
				</Button>
				<input
					ref="importInput"
					type="file"
					accept="application/json,.json"
					class="hidden"
					data-testid="page-import-file"
					@change="handleImportFile"
				/>
				<Input
					v-model="newPageTitle"
					class="flex-1"
					:placeholder="label('titlePlaceholder')"
					:aria-label="$t('admin.pages.titleLabel')"
					@keydown.enter="handleCreatePage"
					@keydown.escape="showNewPageInput = false"
				/>
				<Button
					bg="primary"
					:disabled="!newPageTitle.trim()"
					@click="handleCreatePage"
				>
					{{ $t('admin.pages.create') }}
				</Button>
				<Button
					variant="ghost"
					square
					:title="$t('common.cancel')"
					:aria-label="$t('common.cancel')"
					data-testid="page-new-cancel"
					@click="showNewPageInput = false"
				>
					<Icon name="x" />
				</Button>
			</div>
			<PageFilters
				v-if="ownItems.length"
				v-model:search="search"
				v-model:tag="tag"
				v-model:status="status"
				v-model:sort="sort"
				:tags="tagsStore.names"
				:external="kind === 'post'"
				class="mb-12"
			/>
			<Loading
				v-if="!pages.loaded && !errorMessage"
				:label="$t('admin.pages.loading')"
			/>
			<EmptyState
				v-else-if="pages.loaded && !ownItems.length"
				:title="label('empty')"
				:description="label('emptyHint')"
			>
				<template #action>
					<Button
						bg="primary"
						@click="showNewPageInput = true"
					>
						{{ label('new') }}
					</Button>
				</template>
			</EmptyState>
			<EmptyState
				v-else-if="filtering && !filtered.length"
				icon="search"
				:title="label('noMatch')"
				:description="$t('admin.pages.noMatchHint')"
			>
				<template #action>
					<Button
						variant="outline"
						@click="reset"
					>
						{{ $t('admin.pages.clearFilters') }}
					</Button>
				</template>
			</EmptyState>
			<div
				v-for="page in filtered"
				:key="page.id"
				class="mb-8 flex w-full cursor-pointer items-center rounded-md border border-gray-200 bg-white hover:bg-gray-100"
				data-testid="page-row"
				@pointerenter="hoverStart(page)"
				@pointerleave="hoverEnd"
				@focusin="prefetch(page)"
			>
				<component
					:is="page.externalUrl ? 'button' : RouterLink"
					v-bind="
						page.externalUrl
							? { type: 'button' }
							: { to: { name: 'admin-page-editor', params: { id: page.id } } }
					"
					class="min-w-0 flex-1 cursor-pointer border-none bg-transparent p-12 text-left font-sans text-base text-inherit no-underline"
					@click="page.externalUrl && (editing = page)"
				>
					<span class="text-[15px]">{{ page.title }}</span>
					<Badge
						size="sm"
						dot
						:color="page.status === 'published' ? 'success' : 'secondary'"
						class="ml-8 align-middle"
					>
						{{ page.status === 'published' ? $t('admin.status.published') : $t('admin.status.draft') }}
					</Badge>
					<Badge
						v-if="page.externalUrl"
						size="sm"
						class="ml-8 align-middle"
						data-testid="page-row-external"
					>
						{{ $t('admin.posts.external') }} ↗
					</Badge>
					<span class="mt-2 block text-xs text-gray-400">
						<template v-if="page.externalUrl">{{ linkHost(page.externalUrl) }}</template>
						<template v-else>
							/{{ page.slug }} &middot; {{ $t('admin.pages.blocks', page.blockCount) }}
						</template>
						<template v-if="page.updatedAt">
							&middot; {{ $t('admin.pages.updated', { date: format.date(page.updatedAt) }) }}
						</template>
					</span>
					<span
						v-if="page.tags.length"
						class="mt-6 flex flex-wrap gap-4"
					>
						<Badge
							v-for="name in page.tags"
							:key="name"
							size="sm"
							data-testid="page-row-tag"
							>{{ name }}</Badge
						>
					</span>
				</component>
				<Button
					as="a"
					variant="ghost"
					text="secondary"
					square
					:href="viewHref(page)"
					target="_blank"
					rel="noopener"
					:title="openLabel(page)"
					:aria-label="openLabel(page)"
					data-testid="page-view"
				>
					<Icon name="eye" />
				</Button>
				<ActionMenu
					:items="rowActions(page)"
					test-id="page-actions"
					class="mr-2"
				/>
			</div>
		</div>
	</div>
	<ExternalPostDialog
		v-if="addingExternal || editing?.externalUrl"
		:page="editing"
		@close="((editing = null), (addingExternal = false))"
	/>
	<PageEditDialog
		v-else-if="editing"
		:page="editing"
		@close="editing = null"
	/>
</template>
