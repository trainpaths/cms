/**
 * What an edit of a field that shows `prefix + text + suffix` means for the stored text (TextField): `value` and `caret`
 * are the field's after the edit, `before` the text it showed until then. Typing outside the affixes counts as typing
 * at that end of the text; deleted affixes are ignored. Returns the text and the caret's place in it.
 */
export function readAffixed(
	value: string,
	caret: number,
	before: string,
	prefix: string,
	suffix: string,
): { text: string; caret: number } {
	const shown = before ? prefix + before + suffix : ''
	const added = value.length - shown.length
	if (shown && added > 0) {
		if (caret > shown.length && value.startsWith(shown)) {
			const text = before + value.slice(shown.length)
			return { text, caret: caret - prefix.length - suffix.length }
		}
		if (caret <= added && value.endsWith(shown)) return { text: value.slice(0, added) + before, caret }
	}
	const start = prefix && value.startsWith(prefix) ? prefix.length : 0
	let text = value.slice(start)
	if (suffix && text.endsWith(suffix)) text = text.slice(0, -suffix.length)
	return { text, caret: Math.min(text.length, Math.max(0, caret - start)) }
}
