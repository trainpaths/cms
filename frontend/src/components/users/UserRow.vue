<script setup lang="ts">
import type { ActionItem } from '../ActionMenu.vue'
import ActionMenu from '../ActionMenu.vue'

/** One account in the Users lists: name + badges (slot), email and details below, "…" menu. */
defineProps<{ name?: string | null; email: string; details: string[]; actions: ActionItem[]; blocked: boolean }>()
</script>

<template>
	<li class="flex items-center gap-8 py-8">
		<div
			class="min-w-0 flex-1"
			:class="{ 'opacity-60': blocked }"
		>
			<div class="flex flex-wrap items-center gap-8">
				<span class="text-sm font-medium break-all">{{ name || email }}</span>
				<slot />
			</div>
			<div class="mt-2 text-xs break-words text-black/60">
				{{ [name ? email : '', ...details].filter(Boolean).join(' · ') }}
			</div>
		</div>
		<ActionMenu
			:items="actions"
			test-id="user-actions"
		/>
	</li>
</template>
