<script setup lang="ts">
import { InfoTip } from '@trainpaths/nb-ui'
import { ref } from 'vue'

/** Collapsible group of settings in the right sidebar. `info`: explanation behind an info icon next to the title. */
defineProps<{
	title: string
	info?: string
	defaultOpen?: boolean
}>()

const isOpen = ref(true)
</script>

<template>
	<div class="border-b border-gray-200 py-12">
		<div class="flex items-center gap-4">
			<button
				type="button"
				class="cursor-pointer border-none bg-transparent p-0 text-left text-xs font-semibold tracking-wide text-gray-500 uppercase"
				:aria-expanded="isOpen"
				@click="isOpen = !isOpen"
			>
				{{ title }}
			</button>
			<InfoTip
				v-if="info"
				:text="info"
			/>
			<!-- the rest of the row, for the mouse only -->
			<button
				type="button"
				class="flex-1 cursor-pointer border-none bg-transparent p-0 text-right text-gray-400"
				tabindex="-1"
				aria-hidden="true"
				@click="isOpen = !isOpen"
			>
				{{ isOpen ? '−' : '+' }}
			</button>
		</div>
		<div
			v-show="isOpen"
			class="mt-12"
		>
			<slot />
		</div>
	</div>
</template>
