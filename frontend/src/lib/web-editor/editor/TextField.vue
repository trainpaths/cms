<script setup lang="ts">
import { computed, nextTick } from 'vue'
import { readAffixed } from '../core/affixedText'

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

// one line: pasted line breaks become spaces
const clean = (text: string) => (props.multiline ? text : text.replace(/\s*[\r\n]+\s*/g, ' '))

function onInput(e: Event) {
	const el = e.target as HTMLTextAreaElement
	const read = readAffixed(el.value, el.selectionEnd, model.value, props.prefix, props.suffix)
	const text = clean(read.text)
	const fromEnd = clean(read.text.slice(read.caret)).length
	model.value = text
	// the render may have set the value already (affixes added): that puts the caret behind the suffix
	void nextTick(() => {
		if (el.value !== shown.value) el.value = shown.value
		const caret = shown.value ? Math.max(0, props.prefix.length + text.length - fromEnd) : 0
		if (el.selectionEnd !== caret) el.setSelectionRange(caret, caret)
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
