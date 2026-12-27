<script setup lang="ts">
import { shallowRef } from 'vue'
import type { Editor } from '@tiptap/core'
import type { RichTextNode } from '../../core/types'
import RichTextField from './RichTextField.vue'
import RichTextToolbar from './RichTextToolbar.vue'

/** A rich text field with its own toolbar on top, for texts outside the block canvas (newsletter emails). */
defineProps<{
	doc: RichTextNode | null
	placeholder: string
	/** BCP 47 tag of the text (spell checking) */
	lang: string
}>()
defineEmits<{ update: [doc: RichTextNode | null]; focus: []; blur: [] }>()

const editor = shallowRef<Editor | null>(null)
</script>

<template>
	<div>
		<!-- unzoom: see BlockWrapper -->
		<div
			class="font-cms sticky top-0 z-10 flex min-h-40 flex-wrap items-center rounded-t-lg bg-gray-900 p-6 text-white [zoom:var(--canvas-unzoom,1)]"
		>
			<RichTextToolbar
				v-if="editor"
				:editor="editor"
			/>
		</div>
		<RichTextField
			:doc="doc"
			:placeholder="placeholder"
			:lang="lang"
			field-class="min-h-120"
			@ready="editor = $event"
			@update="$emit('update', $event)"
			@focus="$emit('focus')"
			@blur="$emit('blur')"
		/>
	</div>
</template>
