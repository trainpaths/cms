import { inject, provide, type InjectionKey } from 'vue'
import type { BlockInstance, MediaRef } from './web-editor/core/types'

/** Largest resized width the API makes (`ImageVariants.Widths`); bigger originals never show at full size. */
const MAX_WIDTH = 1920
/** og:image: what link previews ask for at most; the whole original can be many MB. */
const SHARE_WIDTH = 1280

export interface ImageAttrs {
	src: string
	srcset?: string
	sizes?: string
	width?: number
	height?: number
}

/** The fields blocks render from (a `MediaItem` has more). */
export const toMediaRef = ({ id, url, alt, width, height, variantWidths }: MediaRef): MediaRef => ({
	id,
	url,
	alt,
	width,
	height,
	variantWidths,
})

const variantUrl = (media: MediaRef, step: number) => media.url.replace(/\.\w+$/, `-${step}.webp`)

/** Candidates, narrowest first: url + real pixel width (a step above the original's width has the original's size). */
function candidates(media: MediaRef): { url: string; width: number }[] {
	const original = media.width
	const steps = media.variantWidths ?? []
	if (!original || !steps.length) return []
	const list = steps.map((step) => ({ url: variantUrl(media, step), width: Math.min(step, original) }))
	// the API leaves out files that wouldn't be smaller: then the original is the largest one
	if (list.at(-1)!.width < Math.min(original, MAX_WIDTH)) list.push({ url: media.url, width: original })
	return list
}

/**
 * `<img>` attributes of a media asset: `srcset` + `sizes` so the browser loads a file about as large as the image is
 * shown, and `width`/`height` so it reserves the space. Without resized versions (animations, AVIF, not made yet)
 * just the original. `<MediaImage>` does this for you.
 * @param sizes how wide the image is shown, as in the HTML attribute: `(min-width: 768px) 400px, 100vw`
 */
export function imageAttrs(media: MediaRef, sizes = '100vw'): ImageAttrs {
	const size = media.width && media.height ? { width: media.width, height: media.height } : {}
	const list = candidates(media)
	if (!list.length) return { src: media.url, ...size }
	return { src: media.url, srcset: list.map((c) => `${c.url} ${c.width}w`).join(', '), sizes, ...size }
}

/**
 * For an image that keeps its own size up to a maximum box in px (logos: `max-h-40 max-w-160`): the size it ends up
 * with. `srcset` alone would change it (the browser takes an image's own size from `sizes`).
 */
export function fittedImageAttrs(media: MediaRef, [maxWidth, maxHeight]: [number, number]): ImageAttrs {
	if (!media.width || !media.height) return { src: media.url }
	const scale = Math.min(1, maxWidth / media.width, maxHeight / media.height)
	const width = Math.max(1, Math.round(media.width * scale))
	const height = Math.max(1, Math.round(media.height * scale))
	return { ...imageAttrs(media, `${width}px`), width, height }
}

/** The version for link previews (og:image). */
export function shareImage(media: MediaRef): { url: string; width?: number; height?: number } {
	const best = candidates(media)
		.filter((c) => c.url !== media.url && c.width <= SHARE_WIDTH)
		.at(-1)
	if (!best)
		return { url: media.url, ...(media.width && media.height ? { width: media.width, height: media.height } : {}) }
	return { ...best, height: Math.round((media.height! * best.width) / media.width!) }
}

interface PageImages {
	contentWidth: number | null
	priorityBlock: () => string | null
}
const PAGE_IMAGES: InjectionKey<PageImages> = Symbol('page-images')

/** Only an image near the top is worth hurrying: the first one, in the first few top-level blocks. */
const TOP_BLOCKS = 3

function firstImage(blocks: BlockInstance[]): string | null {
	for (const block of blocks) {
		if (block.attributes.mediaId) return block.id
		const inner = firstImage(block.innerBlocks)
		if (inner) return inner
	}
	return null
}

/**
 * Called by the component that lays a page's blocks out (`PageContent`, `PostContent` and overrides of them).
 * `contentWidth`: widest the block column gets in px; the built-in blocks derive `sizes` from it (without it they
 * assume the window's width). `blocks`: whose first image, if near the top, loads first; leave out when something
 * else is the page's first image (a hero).
 */
export function providePageImages(options: { contentWidth?: number; blocks?: () => BlockInstance[] }): void {
	provide(PAGE_IMAGES, {
		contentWidth: options.contentWidth ?? null,
		priorityBlock: () => firstImage((options.blocks?.() ?? []).slice(0, TOP_BLOCKS)),
	})
}

/** Setup only. See `providePageImages`. */
export const usePageImages = (): PageImages => inject(PAGE_IMAGES, { contentWidth: null, priorityBlock: () => null })

/**
 * `sizes` of an image taking `share` (0-1) of the block column, and all of it in windows narrower than `from` px.
 */
export function columnSizes(contentWidth: number | null, share = 1, from = 0): string {
	const fluid = from ? `(min-width: ${from}px) ${Math.round(share * 100)}vw, 100vw` : `${Math.round(share * 100)}vw`
	return contentWidth ? `(min-width: ${contentWidth}px) ${Math.round(contentWidth * share)}px, ${fluid}` : fluid
}
