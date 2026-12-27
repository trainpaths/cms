<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Editor, type JSONContent } from '@tiptap/core'
import { Placeholder, Selection } from '@tiptap/extensions'
import { useBlockDrag } from '../../composables/useBlockDrag'
import { cleanRichText, richTextSource } from '../../core/richText'
import type { RichTextNode } from '../../core/types'
import { cleanPastedHtml, richTextExtensions } from './extensions'

/**
 * Tiptap on one rich text document, without a toolbar (`RichTextToolbar`, gets the editor from `ready`). Emits the
 * cleaned document (null = empty) on every edit, never on open. One instance per text and language (the host keys it):
 * its undo history belongs to one text.
 */
const props = defineProps<{
	doc: RichTextNode | null
	placeholder: string
	/** BCP 47 tag of the text (spell checking) */
	lang: string
	/** Classes of the editable element */
	fieldClass?: string
}>()
const emit = defineEmits<{ ready: [editor: Editor]; update: [doc: RichTextNode | null]; focus: []; blur: [] }>()

const { t } = useI18n()
const { dragged } = useBlockDrag()

const element = ref<HTMLElement | null>(null)
let editor: Editor | null = null
// a line to write on, not an empty document: Tiptap takes it as it is
const contentOf = (doc: RichTextNode | null) =>
	(doc ?? { type: 'doc', content: [{ type: 'paragraph' }] }) as JSONContent
// last document in or out: a prop that differs came from elsewhere
let current = richTextSource(props.doc)

// a sticky toolbar covers the top: keep the cursor out from under it
const scrollSpace = { top: 88, right: 5, bottom: 24, left: 5 }

onMounted(() => {
	editor = new Editor({
		element: element.value,
		extensions: [
			...richTextExtensions,
			Placeholder.configure({ placeholder: () => props.placeholder }),
			// keeps the selection visible while the link field has the focus
			Selection,
		],
		content: contentOf(props.doc),
		// the toolbar does the formatting: "# " or "**" stay what was typed
		enableInputRules: false,
		enablePasteRules: false,
		editorProps: {
			attributes: {
				class: `rich-text cursor-text py-16 outline-hidden ${props.fieldClass ?? ''}`,
				role: 'textbox',
				'aria-multiline': 'true',
				'aria-label': t('editor.richText.label'),
				lang: props.lang,
				'data-testid': 'rich-text-content',
			},
			scrollMargin: scrollSpace,
			scrollThreshold: scrollSpace,
			transformPastedHTML: cleanPastedHtml,
			// a block dragged from the sidebar or canvas isn't text
			handleDrop: () => !!dragged.value,
		},
		onUpdate: ({ editor: e }) => {
			const doc = cleanRichText(e.getJSON() as RichTextNode)
			const source = richTextSource(doc)
			if (source === current) return
			current = source
			emit('update', doc)
		},
		onFocus: () => emit('focus'),
		onBlur: () => emit('blur'),
	})
	emit('ready', editor)
})
onBeforeUnmount(() => editor?.destroy())

// changed elsewhere: machine translation, undo in the block history, the server's newer copy
watch(
	() => props.doc,
	(doc) => {
		const source = richTextSource(doc)
		if (!editor || source === current) return
		current = source
		editor
			.chain()
			.setMeta('addToHistory', false)
			.setContent(contentOf(doc), { emitUpdate: false })
			.run()
	},
)
</script>

<template>
	<div ref="element"></div>
</template>

<style scoped>
@reference "../../../../style.css";

/* Tiptap writes these */
:deep(.selection) {
	@apply bg-cms-primary/20;
}

:deep(hr.ProseMirror-selectednode) {
	@apply ring-2 ring-cms-primary;
}
</style>
