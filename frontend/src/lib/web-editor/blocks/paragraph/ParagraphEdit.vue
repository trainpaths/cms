<script setup lang="ts">
import RichTextAttribute from '../../editor/RichTextAttribute.vue'
import type { BlockInstance } from '../../core/types'

defineProps<{ block: BlockInstance }>()
</script>

<template>
	<RichTextAttribute
		:block="block"
		attribute="text"
		:align="block.attributes.alignment"
		:placeholder="$t('editor.paragraph.placeholder')"
	/>
</template>
