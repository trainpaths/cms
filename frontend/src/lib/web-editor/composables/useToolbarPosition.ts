import { computed, nextTick, onMounted, onUnmounted, ref, watch, type Ref } from 'vue'
import { innerRect } from '../core/innerRect'

// between toolbar and block, px
const GAP = 4
// toolbar's right edge, as a share of the block's width from its left
const RIGHT_EDGE = 0.7

/**
 * Where a block's toolbar goes: above the block, below it when there is no room above. `railStyle` places a rail
 * from there down to the block's end; the toolbar in it is `sticky`, so it stays in reach in a block taller than the
 * canvas. Its right edge is at 70% of the block's width, further right (or left) where the toolbar would leave the
 * canvas otherwise. Follows the sizes of toolbar, block and canvas (the toolbar wraps in a narrow canvas, a link field
 * adds a row).
 */
export function useToolbarPosition(
	wrapperRef: Ref<HTMLElement | null>,
	toolbarRef: Ref<HTMLElement | null>,
	isVisible: Ref<boolean>,
) {
	const below = ref(false)
	const height = ref(36)
	// block's right edge → toolbar's, screen px; null until measured
	const right = ref<number | null>(null)
	// canvas coordinates: the toolbar itself is unzoomed (BlockWrapper)
	const unzoomed = (px: number) => `calc(var(--canvas-unzoom, 1) * ${px}px)`
	const railStyle = computed(() => ({
		right: right.value === null ? `${(1 - RIGHT_EDGE) * 100}%` : unzoomed(right.value),
		...(below.value ? { top: `calc(100% + ${GAP}px)` } : { top: unzoomed(-(height.value + GAP)), bottom: '0' }),
	}))

	function recalculate() {
		const wrapper = wrapperRef.value
		const toolbar = toolbarRef.value
		const scrollContainer = wrapper?.closest('main')
		if (!wrapper || !toolbar || !scrollContainer) return
		if (toolbar.offsetHeight) height.value = toolbar.offsetHeight

		const containerRect = innerRect(scrollContainer)
		const wrapperRect = wrapper.getBoundingClientRect()
		const needed = height.value + GAP
		const spaceAbove = wrapperRect.top - containerRect.top
		const spaceBelow = containerRect.bottom - wrapperRect.bottom
		below.value = spaceAbove < needed && spaceBelow >= needed

		const edge = Math.min(
			Math.max(
				wrapperRect.left + wrapperRect.width * RIGHT_EDGE,
				containerRect.left + toolbar.getBoundingClientRect().width,
			),
			containerRect.right,
		)
		right.value = wrapperRect.right - edge
	}

	let rafId: number | null = null
	function throttledRecalculate() {
		if (rafId !== null) return
		rafId = requestAnimationFrame(() => {
			recalculate()
			rafId = null
		})
	}

	let scrollContainer: HTMLElement | null = null
	let observer: ResizeObserver | null = null

	// only while visible: every block on the canvas has a toolbar
	function observe(visible: boolean) {
		if (visible && toolbarRef.value) {
			for (const el of [toolbarRef.value, wrapperRef.value, scrollContainer]) if (el) observer?.observe(el)
			scrollContainer?.addEventListener('scroll', throttledRecalculate, { passive: true })
		} else {
			observer?.disconnect()
			scrollContainer?.removeEventListener('scroll', throttledRecalculate)
		}
	}

	watch(isVisible, (visible) => {
		observe(visible)
		if (visible) void nextTick(recalculate)
	})

	onMounted(() => {
		observer = new ResizeObserver(throttledRecalculate)
		scrollContainer = wrapperRef.value?.closest('main') ?? null
		if (isVisible.value) {
			observe(true)
			recalculate()
		}
	})

	onUnmounted(() => {
		observe(false)
		if (rafId !== null) cancelAnimationFrame(rafId)
	})

	return { railStyle }
}
