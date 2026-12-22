<script setup lang="ts">
import { defineAsyncComponent } from 'vue'
import { Loading } from '@trainpaths/nb-ui'
import { languageOf } from '../../../i18n/languages'
import { useEditorStore } from '../../../stores/editor'
import { usePageRichText } from '../composables/usePageText'
import { useSelection } from '../composables/useSelection'
import { firstParagraph } from '../core/richText'

/**
 * A post's rich text between hero and blocks (its place in the post layout), in the edited language. Saved with the
 * content (store.setRichText); undo inside it is its own, not the block history.
 */
const store = useEditorStore()
const { clear } = useSelection()
const { value, original, outdated } = usePageRichText()

// Tiptap: a chunk of its own, only for posts
const RichTextEditor = defineAsyncComponent({
	loader: () => import('./richText/RichTextEditor.vue'),
	loadingComponent: Loading,
})
</script>

<template>
	<!-- data-own-keys: useKeyboardNav leaves the keys to the text -->
	<div
		class="mx-auto mt-24 w-full max-w-3xl shrink-0 rounded-lg ring-1 focus-within:ring-2"
		:class="outdated ? 'ring-amber-500' : 'ring-gray-200 focus-within:ring-cms-primary'"
		:title="outdated ? $t('editor.translations.fieldOutdated') : undefined"
		:data-outdated="outdated || undefined"
		data-own-keys
		data-testid="rich-text-edit"
	>
		<RichTextEditor
			:key="`${store.pageId}:${store.editLang}`"
			:doc="value"
			:placeholder="firstParagraph(original) || $t('editor.richText.placeholder')"
			:lang="languageOf(store.editLang).tag"
			@update="store.setRichText"
			@focus="clear"
			@blur="store.savePage()"
		/>
	</div>
</template>
