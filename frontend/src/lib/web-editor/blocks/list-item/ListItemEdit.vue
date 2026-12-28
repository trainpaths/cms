<script setup lang="ts">
import { computed } from 'vue'
import TextField from '../../editor/TextField.vue'
import type { BlockInstance } from '../../core/types'
import { useEditorStore } from '../../../../stores/editor'
import { useBlockText } from '../../composables/useBlockAttribute'

const props = defineProps<{ block: BlockInstance }>()
const store = useEditorStore()
const { value: text, original } = useBlockText(() => props.block, 'text')

const context = computed(() => store.getBlockContext(props.block.id))
const parentBlock = computed(() => {
	const parentId = context.value?.parentId
	return parentId ? store.findBlockById(parentId) : null
})
const isOrdered = computed(() => (parentBlock.value?.attributes.ordered as boolean) ?? false)
const itemIndex = computed(() => (context.value?.index ?? 0) + 1)
const marker = computed(() => (isOrdered.value ? `${itemIndex.value}.` : '\u2022'))
</script>

<template>
	<div class="flex items-start">
		<span class="min-w-16 py-4 text-right text-gray-400">{{ marker }}</span>
		<TextField
			v-model="text"
			class="min-w-0 flex-1 px-8 py-4 text-gray-700"
			:placeholder="original || $t('editor.listItem.placeholder')"
		/>
	</div>
</template>
