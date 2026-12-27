<script setup lang="ts">
import { h, type VNodeChild } from 'vue'
import type { RichTextMarkType, RichTextNode } from '../core/types'
import { HEADING_LEVELS } from '../core/richText'
import { useLanguageSwitch } from '../../../i18n'
import { DEFAULT_LANGUAGE } from '../../../i18n/languages'
import { localeHref } from '../../../public/locale'

/**
 * A rich text document as HTML elements, server-rendered. Links are rendered as they are: pass a document the API
 * validated, or one through `toRichText`. Styles: `.rich-text` in `rich-text.css`,
 * shared with the editor. Nodes and marks it doesn't know render nothing / as plain text; no document, no element.
 */
const props = defineProps<{ doc: RichTextNode | null | undefined }>()

const languageSwitch = useLanguageSwitch()
const alignClasses: Record<string, string> = { center: 'text-center', right: 'text-right' }
const tags: Partial<Record<RichTextMarkType, string>> = { bold: 'strong', italic: 'em', underline: 'u' }

const hrefOf = (node: RichTextNode) => node.marks?.find((mark) => mark.type === 'link')?.attrs?.href

function run(node: RichTextNode): VNodeChild {
	if (node.type === 'hardBreak') return h('br')
	if (node.type !== 'text') return null
	return (node.marks ?? []).reduceRight<VNodeChild>((inner, mark) => {
		const tag = tags[mark.type]
		return tag ? h(tag, [inner]) : inner
	}, node.text ?? '')
}

function link(href: string, children: VNodeChild[]): VNodeChild {
	// external: new tab. Site paths follow the page's language, like link blocks
	const external = /^https?:/i.test(href)
	return h(
		'a',
		{
			href: localeHref(href, languageSwitch?.current.value.code ?? DEFAULT_LANGUAGE.code),
			...(external && { target: '_blank', rel: 'noopener noreferrer' }),
		},
		children,
	)
}

function inline(nodes: RichTextNode[]): VNodeChild[] {
	const result: VNodeChild[] = []
	for (let i = 0; i < nodes.length; ) {
		const href = hrefOf(nodes[i]!)
		const start = i++
		if (!href) {
			result.push(run(nodes[start]!))
			continue
		}
		// one <a> for a link whose words are formatted differently
		while (i < nodes.length && hrefOf(nodes[i]!) === href) i++
		result.push(link(href, nodes.slice(start, i).map(run)))
	}
	return result
}

function block(node: RichTextNode): VNodeChild {
	if (node.type === 'horizontalRule') return h('hr')
	const level = HEADING_LEVELS.find((l) => l === node.attrs?.level) ?? HEADING_LEVELS[0]
	const tag = node.type === 'paragraph' ? 'p' : node.type === 'heading' ? `h${level}` : null
	const align = alignClasses[node.attrs?.textAlign ?? '']
	return tag && h(tag, align ? { class: align } : null, inline(node.content ?? []))
}

const Content = () => (props.doc?.content ?? []).map(block)
</script>

<template>
	<div
		v-if="doc?.content?.length"
		class="rich-text"
		data-testid="rich-text"
	>
		<Content />
	</div>
</template>
