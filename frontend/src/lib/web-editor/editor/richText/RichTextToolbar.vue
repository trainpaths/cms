<script setup lang="ts">
import { computed, nextTick, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import type { Editor } from '@tiptap/core'
import ToolbarDropdown from '../ToolbarDropdown.vue'
import LinkIcon from '../../blocks/link/LinkIcon.vue'
import { HEADING_LEVELS, toRichTextLink } from '../../core/richText'
import AlignIcon from './AlignIcon.vue'
import { alignOptions, type Align } from './align'

/**
 * Formatting of one `RichTextField`: alignment, text style, bold / italic / underline, link, divider. Two rows (buttons,
 * link target) for a dark, wrapping flex parent: `RichTextEditor` or the block toolbar.
 */
const props = defineProps<{ editor: Editor }>()

const { t } = useI18n()

type Style = 'paragraph' | `${(typeof HEADING_LEVELS)[number]}`

// what the toolbar shows, read from the editor after every transaction
const active = shallowRef(readActive(props.editor))

function readActive(e: Editor) {
	const level = HEADING_LEVELS.find((l) => e.isActive('heading', { level: l }))
	return {
		style: (level ? `${level}` : 'paragraph') as Style,
		align: ((['center', 'right'] as const).find((textAlign) => e.isActive({ textAlign })) ?? 'left') as Align,
		bold: e.isActive('bold'),
		italic: e.isActive('italic'),
		underline: e.isActive('underline'),
		href: String(e.getAttributes('link').href ?? ''),
	}
}

watch(
	() => props.editor,
	(editor, _, onCleanup) => {
		const read = () => (active.value = readActive(editor))
		read()
		editor.on('transaction', read)
		onCleanup(() => editor.off('transaction', read))
	},
	{ immediate: true },
)

const styles = computed(() => [
	{ value: 'paragraph' as Style, label: t('editor.richText.paragraph') },
	...HEADING_LEVELS.map((level, i) => ({
		value: `${level}` as Style,
		label: t('editor.heading.level', { n: i + 1 }),
	})),
])
const aligns = computed(() => alignOptions.map((o) => ({ ...o, label: t(o.label) })))
const marks = computed(() => [
	{ name: 'bold' as const, sign: 'B', key: 'B', class: 'font-bold' },
	{ name: 'italic' as const, sign: 'I', key: 'I', class: 'italic' },
	{ name: 'underline' as const, sign: 'U', key: 'U', class: 'underline' },
])

function setStyle(style: Style) {
	const chain = props.editor.chain().focus()
	const level = HEADING_LEVELS.find((l) => `${l}` === style)
	if (level) chain.setHeading({ level }).run()
	else chain.setParagraph().run()
}

function setAlign(align: Align) {
	const chain = props.editor.chain().focus()
	if (align === 'left') chain.unsetTextAlign().run()
	else chain.setTextAlign(align).run()
}

const linkOpen = ref(false)
const linkDraft = ref('')
const linkInvalid = ref(false)
const linkInput = ref<HTMLInputElement | null>(null)

async function toggleLink() {
	linkOpen.value = !linkOpen.value
	linkInvalid.value = false
	if (!linkOpen.value) return void props.editor.commands.focus()
	linkDraft.value = active.value.href
	await nextTick()
	linkInput.value?.focus()
	linkInput.value?.select()
}

function applyLink() {
	const { editor } = props
	const href = toRichTextLink(linkDraft.value)
	if (!href) {
		linkInvalid.value = true
		return
	}
	const chain = editor.chain().focus()
	if (active.value.href) chain.extendMarkRange('link').setLink({ href })
	else if (!editor.state.selection.empty) chain.setLink({ href })
	// nothing selected: the address itself becomes the linked text
	else chain.insertContent({ type: 'text', text: linkDraft.value.trim(), marks: [{ type: 'link', attrs: { href } }] })
	// cursor behind the link: typing on must not replace it
	chain.command(({ tr, commands }) => commands.setTextSelection(tr.selection.to)).run()
	linkOpen.value = false
}

/** After the paragraph the cursor is in: Tiptap's command alone would replace selected text. */
function insertDivider() {
	props.editor
		.chain()
		.focus()
		.command(({ tr, commands }) => {
			const { $to } = tr.selection
			return !$to.parent.isTextblock || commands.setTextSelection($to.end())
		})
		.setHorizontalRule()
		.run()
}

function removeLink() {
	props.editor.chain().focus().extendMarkRange('link').unsetLink().run()
	linkOpen.value = false
}
</script>

<template>
	<!-- mousedown.prevent: the text keeps focus and selection.
		phone: own row below the block toolbar's icon and buttons, else three rows -->
	<div
		class="flex flex-wrap items-center gap-2 max-[480px]:order-1 max-[480px]:w-full"
		role="toolbar"
		:aria-label="$t('editor.richText.toolbar')"
		data-own-keys
		data-testid="rich-text-toolbar"
		@mousedown.prevent
	>
		<ToolbarDropdown
			:model-value="active.align"
			:options="aligns"
			:title="$t('editor.align.title')"
			show-labels
			data-testid="rich-text-align"
			@update:model-value="setAlign"
		>
			<template #default="{ value }">
				<AlignIcon :align="value" />
			</template>
		</ToolbarDropdown>
		<ToolbarDropdown
			:model-value="active.style"
			:options="styles"
			:title="$t('editor.richText.style')"
			data-testid="rich-text-style"
			@update:model-value="setStyle"
		>
			<template #default="{ value }">
				<span class="whitespace-nowrap">{{ styles.find((s) => s.value === value)?.label }}</span>
			</template>
		</ToolbarDropdown>
		<button
			v-for="mark in marks"
			:key="mark.name"
			type="button"
			class="rich-text-btn"
			:class="[mark.class, { 'rich-text-btn--active': active[mark.name] }]"
			:title="`${$t(`editor.richText.${mark.name}`)} (Ctrl+${mark.key})`"
			:aria-label="$t(`editor.richText.${mark.name}`)"
			:aria-pressed="active[mark.name]"
			:data-testid="`rich-text-${mark.name}`"
			@click="editor.chain().focus().toggleMark(mark.name).run()"
		>
			{{ mark.sign }}
		</button>
		<button
			type="button"
			class="rich-text-btn"
			:class="{ 'rich-text-btn--active': active.href || linkOpen }"
			:title="$t('editor.richText.link')"
			:aria-label="$t('editor.richText.link')"
			:aria-pressed="!!active.href"
			:aria-expanded="linkOpen"
			data-testid="rich-text-link"
			@click="toggleLink"
		>
			<LinkIcon class="size-16" />
		</button>
		<button
			type="button"
			class="rich-text-btn"
			:title="$t('editor.richText.divider')"
			:aria-label="$t('editor.richText.divider')"
			data-testid="rich-text-divider"
			@click="insertDivider"
		>
			<span class="block w-16 border-t-2 border-current"></span>
		</button>
	</div>
	<!-- order-last: own row below the block toolbar's buttons, which follow in the DOM -->
	<form
		v-if="linkOpen"
		class="order-last mt-6 flex w-full flex-wrap items-center gap-6"
		data-own-keys
		@submit.prevent="applyLink"
		@keydown.esc.stop="toggleLink"
	>
		<input
			ref="linkInput"
			v-model="linkDraft"
			type="text"
			inputmode="url"
			class="toolbar-input min-w-120 flex-1"
			placeholder="https://… , /…"
			:aria-label="$t('editor.richText.linkTarget')"
			:aria-invalid="linkInvalid"
			data-testid="rich-text-link-input"
			@input="linkInvalid = false"
		/>
		<button
			type="submit"
			class="rich-text-btn"
			data-testid="rich-text-link-apply"
		>
			{{ $t('editor.richText.linkApply') }}
		</button>
		<button
			v-if="active.href"
			type="button"
			class="rich-text-btn"
			data-testid="rich-text-link-remove"
			@click="removeLink"
		>
			{{ $t('editor.richText.linkRemove') }}
		</button>
		<p
			v-if="linkInvalid"
			class="m-0 w-full text-xs text-red-300"
			role="alert"
		>
			{{ $t('editor.richText.linkInvalid') }}
		</p>
	</form>
</template>

<style scoped>
@reference "../../../../style.css";

.rich-text-btn {
	@apply flex h-28 min-w-28 cursor-pointer items-center justify-center rounded border-none bg-transparent px-6 text-sm text-gray-300 hover:bg-gray-700 hover:text-white;
}

.rich-text-btn--active {
	@apply bg-gray-700 text-white;
}
</style>
