<script setup lang="ts">
import { I18nT } from 'vue-i18n'
import { watch, onMounted, onUnmounted } from 'vue'
import BlockList from './BlockList.vue'
import PostHeroEdit from './PostHeroEdit.vue'
import EditorHeader from './EditorHeader.vue'
import EditorLayout from './EditorLayout.vue'
import { useEditorStore } from '../../../stores/editor'
import { useKeyboardNav } from '../composables/useKeyboardNav'
import { CloseButton, Loading } from '@trainpaths/nb-ui'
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

async function handleBack() {
	if (store.isDirty) await store.savePage()
	const kind = store.pageKind
	store.closePage()
	emit('back', kind)
}

onUnmounted(() => {
	// Leaving via the router (not the back button): flush pending edits.
	if (store.isDirty) void store.savePage()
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
			@back="handleBack"
		/>
		<EditorLayout>
			<!-- shared tree: only text is per language -->
			<p
				v-if="store.pageEditable && store.editLang !== DEFAULT_LANGUAGE.code"
				class="font-cms m-0 px-16 pt-8 text-center text-xs text-gray-500"
				data-testid="translation-hint"
			>
				{{ $t('editor.translations.canvasHint', { language: languageLabel(store.editLang) }) }}
			</p>
			<!-- post: hero above the text (the rest of the post layout is fixed) -->
			<PostHeroEdit v-if="store.pageEditable && store.pageKind === 'post'" />
			<BlockList
				v-if="store.pageEditable"
				:blocks="store.blocks"
			/>
			<!-- template-only page (instance config "editable": false): nothing to edit on the canvas -->
			<div
				v-else
				class="font-cms m-auto max-w-400 rounded-lg border border-dashed border-gray-300 p-24 text-center text-sm text-gray-500 [zoom:var(--canvas-unzoom,1)]"
				data-testid="template-page-notice"
			>
				<I18nT
					keypath="editor.templateNotice"
					scope="global"
				>
					<template #template>
						<code class="text-gray-700">{{ store.pageTemplate }}</code>
					</template>
				</I18nT>
			</div>
		</EditorLayout>
	</div>
</template>
