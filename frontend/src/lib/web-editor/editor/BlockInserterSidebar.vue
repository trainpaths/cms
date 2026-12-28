<script setup lang="ts">
import { InfoTip, Input } from '@trainpaths/nb-ui'
import { ref, computed } from 'vue'
import { getRegisteredBlockTypes, createBlockInstance } from '../core/blockRegistry'
import { canNest } from '../core/nesting'
import { useEditorStore } from '../../../stores/editor'
import type { BlockCategory, BlockType } from '../core/types'
import { useBlockDrag } from '../composables/useBlockDrag'
import { scrollBlockIntoView } from './scrollBlockIntoView'
import { useBlockLabels } from '../../../i18n/siteConfigLabels'

const store = useEditorStore()
const blockLabels = useBlockLabels()
const { startDrag, endDrag } = useBlockDrag()
const searchQuery = ref('')

const categories: BlockCategory[] = ['text', 'media', 'containers', 'embeds']

const expanded = ref<Record<string, boolean>>({
	text: true,
	media: true,
	containers: true,
	embeds: true,
})

function toggleCategory(id: string) {
	expanded.value[id] = !expanded.value[id]
}

const allBlocks = computed(() => getRegisteredBlockTypes().filter((bt) => store.offers(bt.name)))

function filteredBlocks(categoryId: BlockCategory): BlockType[] {
	return allBlocks.value.filter((block) => {
		const matchesCategory = block.category === categoryId
		const query = searchQuery.value.toLowerCase()
		const matchesSearch =
			!query ||
			blockLabels.title(block).toLowerCase().includes(query) ||
			blockLabels.description(block).toLowerCase().includes(query)
		return matchesCategory && matchesSearch && canNest(block.name, null)
	})
}

async function insertBlock(name: string) {
	const selectedId = store.selectedBlockId
	let parentId: string | undefined
	let insertIndex: number | undefined

	// Insert after selection, climbing out of parents that don't take this type
	// (e.g. Heading while a Link inside a Card is selected).
	let ctx = selectedId ? store.getBlockContext(selectedId) : null
	while (ctx?.parentId) {
		const parent = store.findBlockById(ctx.parentId)
		if (!parent || canNest(name, parent.name)) break
		ctx = store.getBlockContext(ctx.parentId)
	}
	if (ctx) {
		parentId = ctx.parentId ?? undefined
		insertIndex = ctx.index + 1
	}

	const block = createBlockInstance(name)
	store.addBlock(block, parentId, insertIndex)
	store.selectBlock(block.id)
	store.closeInserterOnMobile()
	await scrollBlockIntoView(block.id)
}

function onDragStart(e: DragEvent, name: string) {
	e.dataTransfer!.effectAllowed = 'copy'
	// Firefox won't start a drag without data; targets read the type from useBlockDrag
	e.dataTransfer!.setData('text/plain', name)
	startDrag({ kind: 'new', name })
}
</script>

<template>
	<div class="flex h-full flex-col">
		<div class="border-b border-gray-200 px-16 py-12">
			<Input
				v-model="searchQuery"
				type="search"
				:placeholder="$t('editor.searchBlocks')"
				:aria-label="$t('editor.searchBlocks')"
			/>
		</div>

		<div class="scrollbar-thin scrollbar-stable flex-1 overflow-y-auto px-8 py-12">
			<div
				v-for="(category, index) in categories"
				:key="index"
				class="mb-16"
			>
				<button
					class="flex w-full cursor-pointer items-center justify-between border-none bg-transparent px-8 py-0 text-left"
					@click="toggleCategory(category)"
				>
					<span class="text-xs font-semibold uppercase tracking-wide text-gray-500">
						{{ $t(`editor.categories.${category}`) }}
					</span>
					<span class="text-gray-400">{{ expanded[category] ? '−' : '+' }}</span>
				</button>

				<div
					v-show="expanded[category]"
					class="mt-4"
				>
					<!-- info icon beside the button, not in it: both are buttons -->
					<div
						v-for="block in filteredBlocks(category)"
						:key="block.name"
						class="flex items-center rounded-md pr-6 hover:bg-gray-100"
					>
						<button
							class="flex min-w-0 flex-1 cursor-grab items-center gap-10 border-none bg-transparent px-8 py-6 text-left active:cursor-grabbing"
							draggable="true"
							:title="$t('editor.insertHint', { title: blockLabels.title(block) })"
							data-testid="inserter-block"
							@click="insertBlock(block.name)"
							@dragstart="onDragStart($event, block.name)"
							@dragend="endDrag"
						>
							<span class="flex size-20 shrink-0 items-center justify-center text-gray-500">
								<component
									:is="block.icon"
									class="h-full w-full"
								/>
							</span>
							<span class="min-w-0 text-sm font-medium wrap-break-word text-gray-700">{{
								blockLabels.title(block)
							}}</span>
						</button>
						<InfoTip
							v-if="block.description"
							:text="blockLabels.description(block)"
						/>
					</div>
					<p
						v-if="filteredBlocks(category).length === 0"
						class="px-8 py-6 text-xs text-gray-400"
					>
						{{ $t('editor.noBlocksFound') }}
					</p>
				</div>
			</div>
		</div>
	</div>
</template>
