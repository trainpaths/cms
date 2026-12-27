<script setup lang="ts">
import { computed, onMounted, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { nanoid } from 'nanoid'
import type { Editor } from '@tiptap/core'
import InlineToolbar from './InlineToolbar.vue'
import { loadRichText, richTextLib } from './loadRichText'
import RichTextView from '../view/RichTextView.vue'
import { languageOf } from '../../../i18n/languages'
import { useEditorStore } from '../../../stores/editor'
import { useBlockRichText } from '../composables/useBlockAttribute'
import { useSelection } from '../composables/useSelection'
import { firstParagraph, textOf } from '../core/richText'
import type { BlockInstance, RichTextNode } from '../core/types'

/**
 * A `richText` attribute of a block, edited on the canvas in the edited language; its formatting sits in the block's
 * toolbar while the block is selected. The text is shown as it is until the editor has loaded.
 */
const props = defineProps<{
	block: BlockInstance
	/** Key of the attribute */
	attribute: string
	placeholder: string
	/** Alignment of a value that is still a plain string (the Text block's old `alignment`) */
	align?: unknown
}>()

const store = useEditorStore()
const { t } = useI18n()
const { isSelected, select } = useSelection()
const { value, original, write } = useBlockRichText(
	() => props.block,
	props.attribute,
	() => props.align,
)

const editor = shallowRef<Editor | null>(null)
const placeholderText = computed(() => firstParagraph(original.value) || textOf(original.value) || props.placeholder)

// from focus to blur = one step in the block history; undo while writing is the text's own
let step = nanoid()

function onFocus() {
	step = nanoid()
	if (!isSelected(props.block.id)) select(props.block.id)
}

const onUpdate = (doc: RichTextNode | null) => write(doc, step)

onMounted(() => loadRichText().catch(() => (store.errorMessage = t('editor.errors.richText'))))
</script>

<template>
	<div :class="{ 'rich-text-inherit': block.attributes.textColor }">
		<template v-if="richTextLib">
			<InlineToolbar
				v-if="editor"
				:show="isSelected(block.id)"
				:block-id="block.id"
			>
				<component
					:is="richTextLib.RichTextToolbar"
					:editor="editor"
				/>
			</InlineToolbar>
			<component
				:is="richTextLib.RichTextField"
				:key="`${store.pageId}:${store.editLang}`"
				:doc="value"
				:placeholder="placeholderText"
				:lang="languageOf(store.editLang).tag"
				@ready="editor = $event"
				@update="onUpdate"
				@focus="onFocus"
				@blur="store.savePage()"
			/>
		</template>
		<!-- same box and line breaks as the field: no jump. No clicks: a link would leave the editor -->
		<RichTextView
			v-else-if="value"
			:doc="value"
			class="pointer-events-none py-16 whitespace-break-spaces"
		/>
		<div
			v-else
			class="rich-text py-16"
		>
			<p
				class="is-editor-empty"
				:data-placeholder="placeholderText"
			>
				<br />
			</p>
		</div>
	</div>
</template>
