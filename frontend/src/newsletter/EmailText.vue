<script setup lang="ts">
import { h, type VNodeChild } from 'vue'
import type { RichTextMarkType, RichTextNode } from '../lib/web-editor/core/types'
import { emailHref, emailTextStyles, linkRuns } from './email'

/**
 * Rich text for a mail: inline styles, absolute links. `styles` replaces those of single elements
 * (`{ h2: 'font-size:28px' }`).
 */
const props = defineProps<{
	doc: RichTextNode | null
	baseUrl: string
	lang: string
	styles?: Partial<typeof emailTextStyles>
}>()

const TAGS: Partial<Record<RichTextMarkType, string>> = { bold: 'strong', italic: 'em', underline: 'u' }
const styleOf = (tag: keyof typeof emailTextStyles) => props.styles?.[tag] ?? emailTextStyles[tag]

function run(node: RichTextNode): VNodeChild {
	if (node.type === 'hardBreak') return h('br')
	return (node.marks ?? []).reduceRight<VNodeChild>((inner, mark) => {
		const tag = TAGS[mark.type]
		return tag ? h(tag, [inner]) : inner
	}, node.text ?? '')
}

function block(node: RichTextNode, index: number): VNodeChild {
	if (node.type === 'horizontalRule') return h('hr', { style: styleOf('hr') })
	const tag = node.type === 'heading' ? (`h${node.attrs?.level ?? 2}` as 'h2' | 'h3' | 'h4') : 'p'
	const align = node.attrs?.textAlign
	const style = [styleOf(tag), index ? '' : 'margin-top:0', align ? `text-align:${align}` : '']
		.filter(Boolean)
		.join(';')
	const content = linkRuns(node).flatMap(({ href, nodes }): VNodeChild[] => {
		const url = href && emailHref(href, props.baseUrl, props.lang)
		return url ? [h('a', { href: url, style: styleOf('a') }, nodes.map(run))] : nodes.map(run)
	})
	// a blank line keeps its height
	return h(tag, { style }, content.length ? content : '\u00a0')
}

const Content = () => (props.doc?.content ?? []).map(block)
</script>

<template>
	<Content />
</template>
