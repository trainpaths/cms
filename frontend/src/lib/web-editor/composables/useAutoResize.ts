import { nextTick, onBeforeUnmount, onMounted, watch, type Ref } from 'vue'

/**
 * Grows a textarea to fit its content; re-measures whenever `value`, the textarea's width or the loaded fonts change.
 * New code: prefer `TextField`, which needs no measuring and renders in the view's element.
 */
export function useAutoResize(el: Ref<HTMLTextAreaElement | null>, value: Ref<string>) {
	function resize() {
		const ta = el.value
		if (!ta) return
		ta.style.height = 'auto'
		ta.style.height = `${ta.scrollHeight}px`
	}

	// only the width: the height is what resize() sets
	let width = 0
	let observer: ResizeObserver | null = null
	function observe(ta: HTMLTextAreaElement | null) {
		observer?.disconnect()
		width = 0
		if (ta) observer?.observe(ta)
	}

	onMounted(() => {
		resize()
		observer = new ResizeObserver(() => {
			const now = el.value?.offsetWidth ?? 0
			if (now === width) return
			width = now
			resize()
		})
		observe(el.value)
		document.fonts.addEventListener('loadingdone', resize)
	})
	onBeforeUnmount(() => {
		observer?.disconnect()
		document.fonts.removeEventListener('loadingdone', resize)
	})
	watch(el, (ta) => {
		observe(ta)
		resize()
	})
	watch(value, () => nextTick(resize))

	return { resize }
}
