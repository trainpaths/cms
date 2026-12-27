import type { BlockInstance, MediaRef, RichTextNode } from '../lib/web-editor'
import { firstParagraph, toRichText } from '../lib/web-editor/core/richText'
import { firmName } from '../lib/siteConfig'
import { shareImage } from '../lib/images'
import { documentTitle, mainHeading, screenTitle } from '../lib/titles'
import { pathOf, type PublicState } from './state'
import { screenOf } from './screens'
import { localePath } from './locale'
import { IS_LOCALIZED, LANGUAGES, languageOf } from '../i18n/languages'

const DESCRIPTION_MAX = 160
/**
 * Admin/CMS icon (package public/favicon.svg); used when the site config has no icon, and in the admin chrome. Bind it
 * (`:src`): a static `src` is resolved as a module at build time, and the file isn't in the app's own publicDir.
 */
export const CMS_ICON = '/favicon.svg'

/** A UI string by message key (the app's i18n `t`): head tags are built outside components. */
export type Translate = (key: string) => string

/** Document title of a public page (also used by client navigation). */
export const pageTitle = (state: Pick<PublicState, 'page' | 'config'>, t: Translate) =>
	documentTitle(state.page, state.config, t('site.notFound.title'))

const escapeAttr = (value: string) =>
	value.replace(/&/g, '&amp;').replace(/"/g, '&quot;').replace(/</g, '&lt;').replace(/>/g, '&gt;')

function* walk(blocks: BlockInstance[]): Generator<BlockInstance> {
	for (const block of blocks) {
		yield block
		yield* walk(block.innerBlocks)
	}
}

function* paragraphs(blocks: BlockInstance[], richText: RichTextNode | null | undefined): Generator<string> {
	yield firstParagraph(richText)
	for (const block of walk(blocks)) if (block.name === 'paragraph') yield firstParagraph(toRichText(block.attributes.text))
}

/** First paragraph text (a post's rich text, then its blocks), whitespace collapsed, cut at a word boundary. */
export function description(blocks: BlockInstance[], richText?: RichTextNode | null): string {
	for (const paragraph of paragraphs(blocks, richText)) {
		const text = paragraph.replace(/\s+/g, ' ').trim()
		if (!text) continue
		if (text.length <= DESCRIPTION_MAX) return text
		const cut = text.slice(0, DESCRIPTION_MAX - 1)
		const space = cut.lastIndexOf(' ')
		return `${space > 80 ? cut.slice(0, space) : cut}…`
	}
	return ''
}

/** The first image (image or card block) on the page, else the site's share image. */
function previewImage(state: PublicState): MediaRef | null {
	const page = state.page
	if (!page) return null
	for (const block of walk(page.blocks)) {
		const id = block.attributes.mediaId
		if (!id) continue
		const media = page.media.find((m) => m.id === id)
		if (media) return media
	}
	return state.config?.shareImage ?? null
}

/**
 * `<head>` tags for a server-rendered public page: title, description (meta description, else the first paragraph),
 * canonical, Open Graph / Twitter card (og:title = the title without the firm name, og:site_name = firm name, og:image =
 * first image or the site's share image, resized), favicon. Link-preview scrapers (Slack, WhatsApp, LinkedIn...) run no JS,
 * so this is all they see.
 */
export function headTags(state: PublicState, t: Translate): string {
	const screen = screenOf(state)
	const title = screen ? screenTitle(t(screen.title), state.config) : pageTitle(state, t)
	const icon = state.config?.icon?.url ?? null
	const tags = [`<title>${escapeAttr(title)}</title>`]

	if (icon) tags.push(`<link rel="icon" href="${escapeAttr(icon)}">`)
	else tags.push(`<link rel="icon" type="image/svg+xml" href="${CMS_ICON}">`)

	// not-found + customer screens
	if (!state.page) {
		tags.push('<meta name="robots" content="noindex">')
		return tags.join('\n')
	}

	const path = pathOf(state.page.slug)
	const url = state.baseUrl + localePath(path, state.lang)
	const desc = state.page.metaDescription.trim() || description(state.page.blocks, state.page.richText)
	const image = previewImage(state)
	const firm = firmName(state.config)
	const meta = (attr: 'name' | 'property', key: string, value: string) =>
		`<meta ${attr}="${key}" content="${escapeAttr(value)}">`

	tags.push(`<link rel="canonical" href="${escapeAttr(url)}">`)
	if (desc) tags.push(meta('name', 'description', desc), meta('property', 'og:description', desc))
	tags.push(
		meta('property', 'og:type', 'website'),
		meta('property', 'og:title', mainHeading(state.page, state.config)),
		meta('property', 'og:url', url),
	)
	if (firm) tags.push(meta('property', 'og:site_name', firm))
	// every language of the page: hreflang alternates + x-default (unprefixed: the default language, or the visitor's
	// remembered one), og:locale (de_CH) + the others as alternates
	if (IS_LOCALIZED) {
		const current = languageOf(state.lang)
		const ogLocale = (tag: string) => tag.replace('-', '_')
		tags.push(meta('property', 'og:locale', ogLocale(current.tag)))
		for (const language of LANGUAGES) {
			const href = escapeAttr(state.baseUrl + localePath(path, language.code))
			tags.push(`<link rel="alternate" hreflang="${language.tag}" href="${href}">`)
			if (language !== current) tags.push(meta('property', 'og:locale:alternate', ogLocale(language.tag)))
		}
		tags.push(`<link rel="alternate" hreflang="x-default" href="${escapeAttr(state.baseUrl + path)}">`)
	}
	if (image) {
		const { url: src, width, height } = shareImage(image)
		tags.push(meta('property', 'og:image', state.baseUrl + src))
		if (width && height)
			tags.push(meta('property', 'og:image:width', String(width)), meta('property', 'og:image:height', String(height)))
	}
	tags.push(meta('name', 'twitter:card', image ? 'summary_large_image' : 'summary'))
	return tags.join('\n')
}

/** JSON for the `<script type="application/json">` state tag; `<` escaped so content can't close the tag. */
export const serializeState = (state: PublicState) => JSON.stringify(state).replace(/</g, '\\u003c')
