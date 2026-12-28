<script setup lang="ts">
import { computed, watch, onMounted, onUnmounted } from 'vue'
import { onBeforeRouteLeave, onBeforeRouteUpdate } from 'vue-router'
import BlockList from './BlockList.vue'
import PostHeroEdit from './PostHeroEdit.vue'
import EditorHeader from './EditorHeader.vue'
import EditorLayout from './EditorLayout.vue'
import { useEditorStore } from '../../../stores/editor'
import { useKeyboardNav } from '../composables/useKeyboardNav'
import { CloseButton, Loading, useUnsavedChanges } from '@trainpaths/nb-ui'
import UnsavedDialog from '../../../components/UnsavedDialog.vue'
import { registerAllBlocks } from '../core/blockTypes'
import { DEFAULT_LANGUAGE, languageLabel } from '../../../i18n/languages'
import type { PageKind } from '../core/types'

const props = defineProps<{
	pageId: string
	/** Public URL prefix for the "View" link, e.g. '' → `/{slug}`. */
	publicBase?: string
	/** Where the draft preview lives, e.g. `/admin/pages/{id}/preview`. */
	previewPath?: string
}>()

const emit = defineEmits<{
	/** the page's kind: the host returns to its list (pages or posts) */
	back: [kind: PageKind]
}>()

// editor-only (public views use core/blockViews.ts); idempotent
registerAllBlocks()

const store = useEditorStore()

useKeyboardNav()

onMounted(() => store.loadPage(props.pageId))
watch(
	() => props.pageId,
	(id) => store.loadPage(id),
)

// every way out (Back, browser history, a link): save, and ask when that fails instead of dropping the edits
const unsaved = useUnsavedChanges(
	computed(() => store.isDirty),
	store.savePage,
)
// the API refuses a page without one
const hasTitle = computed(() => !!store.pageTitle.trim())
async function leave(): Promise<boolean> {
	if (!store.isDirty || (hasTitle.value && (await store.savePage()))) return true
	return unsaved.confirmLeave()
}
onBeforeRouteLeave(leave)
onBeforeRouteUpdate(leave)

// closing or reloading the tab: a request sent now may not arrive, so the browser asks
function warnUnsaved(e: BeforeUnloadEvent) {
	if (store.isDirty) e.preventDefault()
}
onMounted(() => window.addEventListener('beforeunload', warnUnsaved))

onUnmounted(() => {
	window.removeEventListener('beforeunload', warnUnsaved)
	store.closePage()
})

let savedTimer: ReturnType<typeof setTimeout> | undefined
watch(
	() => store.saveStatus,
	(status) => {
		if (status === 'saved') {
			clearTimeout(savedTimer)
			savedTimer = setTimeout(() => {
				if (store.saveStatus === 'saved') store.saveStatus = 'idle'
			}, 2000)
		}
	},
)
</script>

<template>
	<div
		v-if="store.errorMessage"
		class="fixed left-1/2 top-16 z-50 -translate-x-1/2 transform"
	>
		<div
			class="flex items-center gap-12 rounded-md border border-red-200 bg-red-50 px-16 py-8 text-sm text-red-700 shadow-lg"
		>
			<span>{{ store.errorMessage }}</span>
			<CloseButton
				:label="$t('admin.dismiss')"
				@click="store.dismissError()"
			/>
		</div>
	</div>

	<Loading
		v-if="store.loading && !store.pageId"
		:label="$t('editor.loading')"
		fullscreen
	/>

	<div
		v-else-if="store.pageId"
		class="flex h-screen flex-col font-sans"
	>
		<EditorHeader
			:public-base="publicBase ?? ''"
			:preview-path="previewPath"
			@back="emit('back', store.pageKind)"
		/>
		<EditorLayout>
			<!-- shared tree: only text is per language -->
			<p
				v-if="store.editLang !== DEFAULT_LANGUAGE.code"
				class="font-cms m-0 px-16 pt-8 text-center text-xs text-gray-500"
				data-testid="translation-hint"
			>
				{{ $t('editor.translations.canvasHint', { language: languageLabel(store.editLang) }) }}
			</p>
			<!-- post: hero above the blocks (the rest of the post layout is fixed) -->
			<PostHeroEdit v-if="store.pageKind === 'post'" />
			<BlockList :blocks="store.blocks" />
		</EditorLayout>
	</div>

	<UnsavedDialog
		v-if="unsaved.prompting.value"
		:saving="store.saveStatus === 'saving'"
		:can-save="hasTitle"
		:blocked-hint="$t('editor.page.titleRequired')"
		@save="unsaved.answer('save')"
		@discard="unsaved.answer('discard')"
		@cancel="unsaved.answer('cancel')"
	/>
</template>
