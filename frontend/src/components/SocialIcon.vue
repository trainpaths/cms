<script setup lang="ts">
import { computed } from 'vue'
import { Icon } from '@trainpaths/nb-ui'

/**
 * Icon of a social platform by its entry key (`linkedin`, `instagram`...), `currentColor`; platforms without one get a
 * globe. Decorative: show the entry's label next to it (or as `aria-label` of the link around it).
 */
const props = withDefaults(defineProps<{ name: string; size?: number }>(), { size: 16 })

// Feather icons (MIT), 24×24 stroke
const PATHS: Record<string, string[]> = {
	instagram: [
		'M7 2h10a5 5 0 0 1 5 5v10a5 5 0 0 1-5 5H7a5 5 0 0 1-5-5V7a5 5 0 0 1 5-5z',
		'M16 11.37A4 4 0 1 1 12.63 8 4 4 0 0 1 16 11.37z',
		'M17.5 6.5h.01',
	],
	linkedin: [
		'M16 8a6 6 0 0 1 6 6v7h-4v-7a2 2 0 0 0-4 0v7h-4v-7a6 6 0 0 1 6-6z',
		'M2 9h4v12H2z',
		'M4 6a2 2 0 1 0 0-4 2 2 0 0 0 0 4z',
	],
	facebook: ['M18 2h-3a5 5 0 0 0-5 5v3H7v4h3v8h4v-8h3l1-4h-4V7a1 1 0 0 1 1-1h3z'],
	youtube: [
		'M22.54 6.42a2.78 2.78 0 0 0-1.94-2C18.88 4 12 4 12 4s-6.88 0-8.6.46a2.78 2.78 0 0 0-1.94 2A29 29 0 0 0 1 11.75a29 29 0 0 0 .46 5.33A2.78 2.78 0 0 0 3.4 19c1.72.46 8.6.46 8.6.46s6.88 0 8.6-.46a2.78 2.78 0 0 0 1.94-2 29 29 0 0 0 .46-5.25 29 29 0 0 0-.46-5.33z',
		'M9.75 15.02l5.75-3.27-5.75-3.27z',
	],
	github: [
		'M9 19c-5 1.5-5-2.5-7-3m14 6v-3.87a3.37 3.37 0 0 0-.94-2.61c3.14-.35 6.44-1.54 6.44-7A5.44 5.44 0 0 0 20 4.77 5.07 5.07 0 0 0 19.91 1S18.73.65 16 2.48a13.38 13.38 0 0 0-7 0C6.27.65 5.09 1 5.09 1A5.07 5.07 0 0 0 5 4.77a5.44 5.44 0 0 0-1.5 3.78c0 5.42 3.3 6.61 6.44 7A3.37 3.37 0 0 0 9 18.13V22',
	],
}
const paths = computed(() => (Object.hasOwn(PATHS, props.name) ? PATHS[props.name] : undefined))
</script>

<template>
	<svg
		v-if="paths"
		:width="size"
		:height="size"
		viewBox="0 0 24 24"
		fill="none"
		stroke="currentColor"
		stroke-width="2"
		stroke-linecap="round"
		stroke-linejoin="round"
		class="shrink-0"
		aria-hidden="true"
		:data-icon="name"
	>
		<path
			v-for="d in paths"
			:key="d"
			:d="d"
		/>
	</svg>
	<Icon
		v-else
		name="globe"
		:size="size"
		class="shrink-0"
	/>
</template>
