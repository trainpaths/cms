<script setup lang="ts">
import { computed } from 'vue'
import { encode } from 'uqr'

/** Drawn here, in the browser: the text holds the secret of the authenticator app and must not go to any service. */
const props = defineProps<{ text: string; label: string }>()

const qr = computed(() => encode(props.text, { ecc: 'M', border: 2 }))
const path = computed(() =>
	qr.value.data.flatMap((row, y) => row.flatMap((dark, x) => (dark ? `M${x} ${y}h1v1h-1z` : []))).join(''),
)
</script>

<template>
	<svg
		:viewBox="`0 0 ${qr.size} ${qr.size}`"
		role="img"
		:aria-label="label"
		shape-rendering="crispEdges"
		class="bg-white text-black"
	>
		<path
			:d="path"
			fill="currentColor"
		/>
	</svg>
</template>
