<script setup lang="ts">
import { computed, onBeforeUnmount, onErrorCaptured, onMounted, ref } from 'vue'
import PageView from '../../../views/PageView.vue'
import type { TemplatePage } from '../../../public/templates'
import type { PageKind } from '../core/types'

/**
 * Measures the column the public page puts its blocks in: renders the page's real layout (template, post or page
 * layout, the instance's overrides) invisibly at the canvas's width, with one stand-in block, and reports where that block
 * ends up. So the editor needs no copy of the site's max widths. Remount it (`key`) for another layout.
 */
const props = defineProps<{ kind: PageKind; template: string | null }>()
/** Percent of the canvas's width; null = the layout shows no blocks or failed: whole canvas. */
const emit = defineEmits<{ measure: [column: { left: number; width: number } | null] }>()

const PROBE = 'column-probe'
// unknown block: no view that could bring a container of its own
const page = computed<TemplatePage>(() => ({
	title: '',
	slug: '',
	kind: props.kind,
	template: props.template,
	blocks: [{ id: PROBE, name: PROBE, attributes: {}, innerBlocks: [] }],
	media: [],
	tags: [],
	fields: {},
}))

const root = ref<HTMLElement | null>(null)
const failed = ref(false)

function measure() {
	const block = root.value?.querySelector(`[data-unknown-block="${PROBE}"]`)?.parentElement
	const canvas = root.value?.getBoundingClientRect()
	const rect = block?.getBoundingClientRect()
	if (!canvas?.width || !rect?.width) return emit('measure', null)
	// shares: the same in a zoomed canvas
	const percent = (px: number) => (px / canvas.width) * 100
	emit('measure', { left: percent(rect.left - canvas.left), width: percent(rect.width) })
}

let observer: ResizeObserver | null = null
onMounted(() => {
	measure()
	observer = new ResizeObserver(measure)
	if (root.value) observer.observe(root.value)
	// also when only the column changes: late styles, a breakpoint of the window
	const block = root.value?.querySelector(`[data-unknown-block="${PROBE}"]`)
	if (block) observer.observe(block)
})
onBeforeUnmount(() => observer?.disconnect())

// a site layout that can't render without real content must not take the editor down
onErrorCaptured((error) => {
	console.warn('[cms] page layout failed in the editor, blocks use the whole canvas', error)
	failed.value = true
	emit('measure', null)
	return false
})
</script>

<template>
	<!-- invisible, not display: none: it has to be laid out -->
	<div
		ref="root"
		class="pointer-events-none invisible absolute inset-x-0 top-0 h-0 overflow-hidden"
		aria-hidden="true"
		inert
		data-testid="page-column-probe"
	>
		<PageView
			v-if="!failed"
			:page="page"
			:config="null"
		/>
	</div>
</template>
