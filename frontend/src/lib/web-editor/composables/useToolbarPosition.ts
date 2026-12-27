import { computed, nextTick, onMounted, onUnmounted, ref, watch, type Ref } from 'vue'

// between toolbar and block, px
const GAP = 4

/**
 * Where a block's toolbar goes: above the block, below it when there is no room above. `railStyle` places a rail
 * from there down to the block's end; the toolbar in it is `sticky`, so it stays in reach in a block taller than the
 * canvas. Follows the toolbar's height (it wraps in a narrow canvas, a link field adds a row).
 */
export function useToolbarPosition(
	wrapperRef: Ref<HTMLElement | null>,
	toolbarRef: Ref<HTMLElement | null>,
	isVisible: Ref<boolean>,
) {
	const below = ref(false)
	const height = ref(36)
	// canvas coordinates: the toolbar itself is unzoomed (BlockWrapper)
	const railStyle = computed(() =>
		below.value
			? { top: `calc(100% + ${GAP}px)` }
			: { top: `calc(var(--canvas-unzoom, 1) * ${-(height.value + GAP)}px)`, bottom: '0' },
	)

	function recalculate() {
		const wrapper = wrapperRef.value
		const toolbar = toolbarRef.value
		const scrollContainer = wrapper?.closest('main')
		if (!wrapper || !toolbar || !scrollContainer) return
		if (toolbar.offsetHeight) height.value = toolbar.offsetHeight

		const containerRect = scrollContainer.getBoundingClientRect()
		const wrapperRect = wrapper.getBoundingClientRect()
		const needed = height.value + GAP
		const spaceAbove = wrapperRect.top - containerRect.top
		const spaceBelow = containerRect.bottom - wrapperRect.bottom
		below.value = spaceAbove < needed && spaceBelow >= needed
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
			observer?.observe(toolbarRef.value)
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
