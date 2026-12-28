<script setup lang="ts">
import { computed } from 'vue'
import { getRegisteredBlockTypes, createBlockInstance } from '../core/blockRegistry'
import { canNest } from '../core/nesting'
import { useEditorStore } from '../../../stores/editor'
import { useBlockLabels } from '../../../i18n/siteConfigLabels'

/** Buttons that add a block at the end of a container. */
const props = defineProps<{ parentId: string }>()
const store = useEditorStore()

const blockLabels = useBlockLabels()

const blockTypes = computed(() => {
	const parentName = store.findBlockById(props.parentId)?.name ?? null
	return getRegisteredBlockTypes().filter((bt) => store.offers(bt.name) && canNest(bt.name, parentName))
})

function insert(name: string) {
	const block = createBlockInstance(name)
	store.addBlock(block, props.parentId)
}
</script>

<template>
	<div class="mt-8 flex gap-6">
		<button
			v-for="bt in blockTypes"
			:key="bt.name"
			class="cursor-pointer rounded border border-dashed border-gray-400 bg-transparent px-12 py-4 text-sm text-gray-500 hover:border-gray-500 hover:bg-gray-100 hover:text-gray-700"
			@click="insert(bt.name)"
		>
			+ {{ blockLabels.title(bt) }}
		</button>
	</div>
</template>
