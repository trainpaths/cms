/** What an element shows of its content, in screen px: its box without borders and scrollbar. */
export function innerRect(el: Element) {
	const { left, top } = el.getBoundingClientRect()
	const x = left + el.clientLeft
	const y = top + el.clientTop
	return { left: x, top: y, right: x + el.clientWidth, bottom: y + el.clientHeight }
}
