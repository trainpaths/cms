<script setup lang="ts">
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import { Button, Icon } from '@trainpaths/nb-ui'
import { useEditorStore } from '../../../stores/editor'
import { usePublishState } from '../composables/usePublishState'
import { usePageText } from '../composables/usePageText'
import EditLanguageSelect from './EditLanguageSelect.vue'
import { DEFAULT_LANGUAGE } from '../../../i18n/languages'
import { localePath } from '../../../public/locale'

const props = defineProps<{
	publicBase: string
	previewPath?: string
}>()

const emit = defineEmits<{
	back: []
}>()

const store = useEditorStore()
const { published: isPublished, canPublish, publishLabel, publishHint, publish, unpublish } = usePublishState()

// in the language being edited
const viewHref = computed(() => {
	const translating = store.editLang !== DEFAULT_LANGUAGE.code
	if (isPublished.value) return `${props.publicBase}${localePath(`/${store.pageSlug}`, store.editLang)}`
	if (!props.previewPath) return ''
	return translating ? `${props.previewPath}?lang=${store.editLang}` : props.previewPath
})

// the preview shows the saved copy: save first. The public page shows the published one, nothing to save for
async function saveThenPreview(e: MouseEvent) {
	if (isPublished.value || !store.isDirty) return
	e.preventDefault()
	const { href } = e.currentTarget as HTMLAnchorElement
	// opened before the save: after it the browser may block it as a popup
	const tab = window.open('', '_blank')
	if (await store.savePage()) tab?.location.replace(href)
	else tab?.close()
}

const {
	value: title,
	original: originalTitle,
	outdated: titleOutdated,
	startStep: startTitleStep,
} = usePageText('title')
</script>

<template>
	<!-- z-40: over the sidebars (z-30), the language menu opens across them -->
	<header
		class="sticky top-0 z-40 flex h-56 items-center justify-between gap-8 border-b border-gray-200 bg-white px-8 md:gap-12 md:px-16"
	>
		<div class="flex min-w-0 flex-1 items-center gap-4 md:gap-8">
			<button
				class="header-icon-btn"
				:title="$t('common.back')"
				:aria-label="$t('common.back')"
				@click="emit('back')"
			>
				<Icon
					name="arrow"
					:size="18"
				/>
			</button>
			<button
				class="header-icon-btn"
				:class="{ 'header-icon-btn--active': store.showInserterSidebar }"
				:title="$t('editor.header.leftSidebarHint')"
				:aria-label="$t('editor.header.leftSidebar')"
				:aria-pressed="store.showInserterSidebar"
				data-testid="toggle-left-sidebar"
				@click="store.toggleInserterSidebar()"
			>
				<Icon
					name="panel"
					:size="18"
				/>
			</button>
			<!-- < sm: hidden, no room (title + publish live in the Page tab there); content width: language select sits right after it -->
			<input
				v-model="title"
				:placeholder="originalTitle"
				:title="titleOutdated ? $t('editor.translations.fieldOutdated') : undefined"
				:class="{ 'underline decoration-amber-500 decoration-wavy': titleOutdated }"
				:aria-label="$t('editor.page.title')"
				data-testid="page-title"
				class="m-0 field-sizing-content min-w-0 truncate border-none bg-transparent text-xl font-semibold text-gray-900 outline-hidden focus:ring-1 focus:ring-primary max-sm:hidden"
				@focus="startTitleStep"
			/>
			<EditLanguageSelect />
		</div>
		<div class="flex shrink-0 items-center gap-4 md:gap-8">
			<button
				class="toolbar-btn"
				:title="$t('editor.header.undo')"
				:disabled="!store.canUndo"
				@click="store.undo()"
			>
				&#8630;
			</button>
			<button
				class="toolbar-btn"
				:title="$t('editor.header.redo')"
				:disabled="!store.canRedo"
				@click="store.redo()"
			>
				&#8631;
			</button>
			<span
				v-if="store.saveStatus === 'saved'"
				class="hidden text-sm text-green-600 md:inline"
				>{{ $t('editor.header.saved') }}</span
			>
			<!-- md+ only: phones already edit at their own width. Pressed (colour) = mobile view on, like the sidebar toggles -->
			<button
				class="header-icon-btn max-md:hidden!"
				:class="{ 'header-icon-btn--active': store.mobileView }"
				:title="store.mobileView ? $t('editor.header.desktopView') : $t('editor.header.mobileView')"
				:aria-label="$t('editor.header.mobileViewLabel')"
				:aria-pressed="store.mobileView"
				data-testid="toggle-mobile-view"
				@click="store.toggleMobileView()"
			>
				<Icon
					name="smartphone"
					:size="18"
				/>
			</button>
			<RouterLink
				v-if="viewHref"
				:to="viewHref"
				class="header-icon-btn no-underline"
				:title="isPublished ? $t('admin.pages.view') : $t('admin.pages.previewDraft')"
				:aria-label="isPublished ? $t('admin.pages.view') : $t('admin.pages.previewDraft')"
				target="_blank"
				data-testid="page-view"
				@click="saveThenPreview"
			>
				<Icon
					name="eye"
					:size="18"
				/>
			</RouterLink>
			<Button
				bg="primary"
				square
				class="shrink-0"
				:loading="store.saveStatus === 'saving'"
				:title="
					store.saveStatus === 'saving'
						? $t('common.saving')
						: store.isDirty
							? $t('editor.header.saveHint')
							: $t('editor.header.noChanges')
				"
				:aria-label="$t('common.save')"
				data-testid="page-save"
				:disabled="!store.isDirty"
				@click="store.savePage()"
			>
				<Icon
					name="save"
					:size="18"
				/>
			</Button>
			<!-- md+: text button; < md: globe icon (same rules) -->
			<Button
				bg="primary"
				variant="outline"
				class="whitespace-nowrap max-md:hidden"
				:title="publishHint"
				:disabled="!canPublish"
				data-testid="page-publish"
				@click="publish"
			>
				{{ publishLabel }}
			</Button>
			<Button
				bg="primary"
				variant="outline"
				square
				class="shrink-0 md:hidden"
				:title="publishHint"
				:aria-label="publishLabel"
				:disabled="!canPublish"
				data-testid="page-publish-icon"
				@click="publish"
			>
				<Icon
					name="globe"
					:size="18"
				/>
			</Button>
			<!-- < lg: icon only; < sm: hidden, the Page tab has it -->
			<Button
				v-if="isPublished"
				variant="outline"
				text="secondary"
				border="secondary"
				class="whitespace-nowrap max-sm:hidden max-lg:px-8"
				:title="$t('editor.publish.unpublish')"
				:aria-label="$t('editor.publish.unpublish')"
				:disabled="store.publishing"
				data-testid="page-unpublish"
				@click="unpublish"
			>
				<Icon
					name="globe-slash"
					:size="16"
				/>
				<span class="max-lg:hidden">{{ $t('editor.publish.unpublish') }}</span>
			</Button>
			<button
				class="header-icon-btn"
				:class="{ 'header-icon-btn--active': store.showSettingsPanel }"
				:title="$t('editor.header.rightSidebar')"
				:aria-label="$t('editor.header.rightSidebar')"
				:aria-pressed="store.showSettingsPanel"
				data-testid="toggle-right-sidebar"
				@click="store.toggleSettingsPanel()"
			>
				<Icon
					name="panel"
					:size="18"
					:rotate="180"
				/>
			</button>
		</div>
	</header>
</template>

<style>
@reference "../../../style.css";

/* square icon button; --active = sidebar open */
.header-icon-btn {
	@apply flex size-32 shrink-0 md:size-36 cursor-pointer items-center justify-center rounded border border-transparent bg-transparent text-gray-600 hover:bg-gray-100 hover:text-gray-900;
}

.header-icon-btn--active {
	@apply bg-primary/10 text-primary hover:bg-primary/15 hover:text-primary;
}

.toolbar-btn {
	@apply cursor-pointer rounded border-none bg-transparent px-8 py-2 text-gray-600 hover:bg-gray-100 disabled:cursor-not-allowed disabled:opacity-30;
}
</style>
