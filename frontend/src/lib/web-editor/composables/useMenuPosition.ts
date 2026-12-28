import { onBeforeUnmount, ref, watch, type CSSProperties, type Ref } from 'vue'
import { innerRect } from '../core/innerRect'

// between button and menu, px
const GAP = 4

/**
 * Where a dropdown's menu goes so that all of it shows on the canvas (`main`; the window outside the editor): below
 * the button and aligned to its left edge, to its right edge without room on the right, above it without room below.
 * Fits nowhere → pushed inside / scrolls. `menuStyle` is relative to `anchorRef` (the positioned parent). Call it in
 * unzoomed chrome only (block toolbars undo the canvas zoom).
 */
export function useMenuPosition(
	anchorRef: Ref<HTMLElement | null>,
	menuRef: Ref<HTMLElement | null>,
	open: Ref<boolean>,
) {
	const menuStyle = ref<CSSProperties>({})

	function place() {
		const menu = menuRef.value
		if (!anchorRef.value || !menu) return
		const anchor = anchorRef.value.getBoundingClientRect()
		const page = document.documentElement
		const area = { left: 0, top: 0, right: page.clientWidth, bottom: page.clientHeight }
		const main = anchorRef.value.closest('main')
		if (main) {
			const canvas = innerRect(main)
			area.left = Math.max(area.left, canvas.left)
			area.top = Math.max(area.top, canvas.top)
			area.right = Math.min(area.right, canvas.right)
			area.bottom = Math.min(area.bottom, canvas.bottom)
		}

		const width = menu.offsetWidth
		const left = anchor.left + width <= area.right ? anchor.left : anchor.right - width
		// whole height, also while `maxHeight` cuts it
		const height = menu.scrollHeight
		const below = area.bottom - anchor.bottom - GAP
		const above = anchor.top - area.top - GAP
		const up = height > below && above > below
		menuStyle.value = {
			left: `${Math.max(left, area.left) - anchor.left}px`,
			[up ? 'bottom' : 'top']: `calc(100% + ${GAP}px)`,
			maxWidth: `${area.right - area.left}px`,
			maxHeight: `${Math.max(up ? above : below, 0)}px`,
		}
	}

	function follow(on: boolean) {
		const change = on ? window.addEventListener : window.removeEventListener
		change('resize', place)
		// capture: scroll events of the canvas don't bubble
		change('scroll', place, { capture: true })
	}

	// post: the menu is in the DOM, not painted yet
	watch(
		open,
		(isOpen) => {
			follow(isOpen)
			if (isOpen) place()
		},
		{ flush: 'post' },
	)
	onBeforeUnmount(() => follow(false))

	return { menuStyle }
}
