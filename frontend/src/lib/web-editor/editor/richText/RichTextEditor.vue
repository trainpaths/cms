<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Editor, type JSONContent } from '@tiptap/core'
import { Placeholder, Selection } from '@tiptap/extensions'
import ToolbarDropdown from '../ToolbarDropdown.vue'
import AlignIcon from '../../blocks/paragraph/AlignIcon.vue'
import LinkIcon from '../../blocks/link/LinkIcon.vue'
import { alignOptions, type Align } from '../../blocks/paragraph/align'
import { useBlockDrag } from '../../composables/useBlockDrag'
import { HEADING_LEVELS, cleanRichText, richTextSource, toRichTextLink } from '../../core/richText'
import type { RichTextNode } from '../../core/types'
import { cleanPastedHtml, richTextExtensions } from './extensions'

/**
 * Tiptap on one rich text document, with its toolbar. Emits the cleaned document (null = empty) on every edit, never
 * on open. One instance per page and language (the host keys it): its undo history belongs to one text.
 */
const props = defineProps<{
	doc: RichTextNode | null
	placeholder: string
	/** BCP 47 tag of the text (spell checking) */
	lang: string
}>()
const emit = defineEmits<{ update: [doc: RichTextNode | null]; focus: []; blur: [] }>()

const { t } = useI18n()
const { dragged } = useBlockDrag()

type Style = 'paragraph' | `${(typeof HEADING_LEVELS)[number]}`

const element = ref<HTMLElement | null>(null)
let editor: Editor | null = null
// a line to write on, not EMPTY_RICH_TEXT: Tiptap takes a document as it is
const contentOf = (doc: RichTextNode | null) =>
	(doc ?? { type: 'doc', content: [{ type: 'paragraph' }] }) as JSONContent
// what the toolbar shows, read from the editor after every transaction
const active = shallowRef({
	style: 'paragraph' as Style,
	align: 'left' as Align,
	bold: false,
	italic: false,
	underline: false,
	href: '',
})
// last document in or out: a prop that differs came from elsewhere
let current = richTextSource(props.doc)

function readActive(e: Editor) {
	const level = HEADING_LEVELS.find((l) => e.isActive('heading', { level: l }))
	active.value = {
		style: level ? `${level}` : 'paragraph',
		align: (['center', 'right'] as const).find((textAlign) => e.isActive({ textAlign })) ?? 'left',
		bold: e.isActive('bold'),
		italic: e.isActive('italic'),
		underline: e.isActive('underline'),
		href: String(e.getAttributes('link').href ?? ''),
	}
}

onMounted(() => {
	editor = new Editor({
		element: element.value,
		extensions: [
			...richTextExtensions,
			Placeholder.configure({ placeholder: () => props.placeholder }),
			// keeps the selection visible while the link field has the focus
			Selection,
		],
		content: contentOf(props.doc),
		// the toolbar does the formatting: "# " or "**" stay what was typed
		enableInputRules: false,
		enablePasteRules: false,
		editorProps: {
			attributes: {
				class: 'rich-text min-h-120 py-16 outline-hidden',
				role: 'textbox',
				'aria-multiline': 'true',
				'aria-label': t('editor.richText.label'),
				lang: props.lang,
				'data-testid': 'rich-text-content',
			},
			transformPastedHTML: cleanPastedHtml,
			// a block dragged from the sidebar or canvas isn't text
			handleDrop: () => !!dragged.value,
		},
		onTransaction: ({ editor: e }) => readActive(e),
		onUpdate: ({ editor: e }) => {
			const doc = cleanRichText(e.getJSON() as RichTextNode)
			const source = richTextSource(doc)
			if (source === current) return
			current = source
			emit('update', doc)
		},
		onFocus: () => emit('focus'),
		onBlur: () => emit('blur'),
	})
	readActive(editor)
})
onBeforeUnmount(() => editor?.destroy())

// changed elsewhere: machine translation, undo of it, the server's newer copy
watch(
	() => props.doc,
	(doc) => {
		const source = richTextSource(doc)
		if (!editor || source === current) return
		current = source
		editor
			.chain()
			.setMeta('addToHistory', false)
			.setContent(contentOf(doc), { emitUpdate: false })
			.run()
	},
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
	const chain = editor?.chain().focus()
	const level = HEADING_LEVELS.find((l) => `${l}` === style)
	if (level) chain?.setHeading({ level }).run()
	else chain?.setParagraph().run()
}

function setAlign(align: Align) {
	const chain = editor?.chain().focus()
	if (align === 'left') chain?.unsetTextAlign().run()
	else chain?.setTextAlign(align).run()
}

const linkOpen = ref(false)
const linkDraft = ref('')
const linkInvalid = ref(false)
const linkInput = ref<HTMLInputElement | null>(null)

async function toggleLink() {
	linkOpen.value = !linkOpen.value
	linkInvalid.value = false
	if (!linkOpen.value) return void editor?.commands.focus()
	linkDraft.value = active.value.href
	await nextTick()
	linkInput.value?.focus()
	linkInput.value?.select()
}

function applyLink() {
	if (!editor) return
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
	editor
		?.chain()
		.focus()
		.command(({ tr, commands }) => {
			const { $to } = tr.selection
			return !$to.parent.isTextblock || commands.setTextSelection($to.end())
		})
		.setHorizontalRule()
		.run()
}

function removeLink() {
	editor?.chain().focus().extendMarkRange('link').unsetLink().run()
	linkOpen.value = false
}
</script>

<template>
	<div>
		<!-- mousedown.prevent: the text keeps focus and selection; unzoom: see BlockWrapper -->
		<div
			class="font-cms sticky top-0 z-10 rounded-t-lg bg-gray-900 p-6 text-white [zoom:var(--canvas-unzoom,1)]"
			role="toolbar"
			:aria-label="$t('editor.richText.toolbar')"
			data-testid="rich-text-toolbar"
		>
			<div
				class="flex flex-wrap items-center gap-2"
				@mousedown.prevent
			>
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
					@click="editor?.chain().focus().toggleMark(mark.name).run()"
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
			<form
				v-if="linkOpen"
				class="mt-6 flex flex-wrap items-center gap-6"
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
		</div>
		<div ref="element"></div>
	</div>
</template>

<style scoped>
@reference "../../../../style.css";

.rich-text-btn {
	@apply flex h-28 min-w-28 cursor-pointer items-center justify-center rounded border-none bg-transparent px-6 text-sm text-gray-300 hover:bg-gray-700 hover:text-white;
}

.rich-text-btn--active {
	@apply bg-gray-700 text-white;
}

/* Tiptap writes these */
:deep(.is-editor-empty:first-child)::before {
	content: attr(data-placeholder);
	@apply pointer-events-none float-left h-0 text-gray-400 italic;
}

:deep(.selection) {
	@apply bg-cms-primary/20;
}

:deep(hr.ProseMirror-selectednode) {
	@apply ring-2 ring-cms-primary;
}
</style>
