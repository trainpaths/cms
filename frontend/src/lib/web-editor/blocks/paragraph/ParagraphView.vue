<script setup lang="ts">
import { computed } from 'vue'
import type { BlockInstance } from '../../core/types'
import { toRichText } from '../../core/richText'
import RichTextView from '../../view/RichTextView.vue'

// no text: no element. Padding: .rich-text brings the px
const props = defineProps<{ block: BlockInstance }>()

// `alignment`: strings from before the documents
const doc = computed(() => toRichText(props.block.attributes.text, props.block.attributes.alignment))
</script>

<template>
	<RichTextView
		:doc="doc"
		class="py-16"
		:class="{ 'rich-text-inherit': block.attributes.textColor }"
	/>
</template>
