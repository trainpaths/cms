<script setup lang="ts">
import { computed, nextTick } from 'vue'

/**
 * Plain text edited on the canvas inside the element the page renders (`tag`, with the view's classes on it), so the site's
 * typography applies and the text wraps as on the page. A hidden copy of the text sizes the grid cell, the textarea on
 * top fills it: nothing to measure when the width, the zoom or the font changes. One line of text unless `multiline`:
 * Enter is ignored, pasted line breaks become spaces. `prefix` / `suffix` are shown round a non-empty text (e.g. «»), not
 * stored.
 */
const props = withDefaults(
	defineProps<{ tag?: string; placeholder?: string; multiline?: boolean; prefix?: string; suffix?: string }>(),
	{ tag: 'div', placeholder: '', multiline: false, prefix: '', suffix: '' },
)
const model = defineModel<string>({ required: true })

const shown = computed(() => (model.value ? props.prefix + model.value + props.suffix : ''))

function onInput(e: Event) {
	const el = e.target as HTMLTextAreaElement
	const fromEnd = el.value.length - el.selectionEnd
	let text = props.multiline ? el.value : el.value.replace(/\s*[\r\n]+\s*/g, ' ')
	if (props.prefix && text.startsWith(props.prefix)) text = text.slice(props.prefix.length)
	if (props.suffix && text.endsWith(props.suffix)) text = text.slice(0, -props.suffix.length)
	model.value = text
	// prefix/suffix added or put back: the caret stays where it was, inside them
	void nextTick(() => {
		if (el.value === shown.value) return
		el.value = shown.value
		const min = shown.value ? props.prefix.length : 0
		const max = shown.value.length - (shown.value ? props.suffix.length : 0)
		const caret = Math.min(max, Math.max(min, el.value.length - fromEnd))
		el.setSelectionRange(caret, caret)
	})
}

function onEnter(e: KeyboardEvent) {
	if (!props.multiline) e.preventDefault()
}
</script>

<template>
	<component
		:is="tag"
		class="grid grid-cols-[minmax(0,1fr)] *:col-start-1 *:row-start-1"
	>
		<!-- trailing space: an empty last line keeps its height -->
		<span
			class="invisible whitespace-pre-wrap wrap-break-word"
			aria-hidden="true"
			>{{ shown || placeholder }}&#32;</span
		>
		<textarea
			:value="shown"
			rows="1"
			class="m-0 size-full resize-none overflow-hidden border-none bg-transparent p-0 wrap-break-word outline-hidden [text-align:inherit] placeholder:text-current/40 focus:ring-0"
			:placeholder="placeholder"
			@input="onInput"
			@keydown.enter="onEnter"
		/>
	</component>
</template>
