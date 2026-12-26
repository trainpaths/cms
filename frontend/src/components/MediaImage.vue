<script setup lang="ts">
import { computed } from 'vue'
import type { MediaRef } from '../lib/web-editor/core/types'
import { fittedImageAttrs, imageAttrs } from '../lib/images'

/**
 * An uploaded image at the size it is shown: resized WebP versions (`srcset`), space reserved (`width`/`height`),
 * loaded when scrolled near. Class, style and listeners go to the `<img>`; nothing without `media`.
 */
const props = defineProps<{
	media: MediaRef | null | undefined
	/** How wide it is shown, as the HTML attribute: `(min-width: 768px) 400px, 100vw`. Default: the window's width. */
	sizes?: string
	/** Instead of `sizes`, for an image that keeps its own size up to [width, height] px (logos with `max-w-* max-h-*`). */
	fit?: [number, number]
	/** Default: the media object's alt text. */
	alt?: string
	/** Visible right away: don't wait for scrolling. */
	eager?: boolean
	/** The page's first large image: eager, and before other downloads. One per page. */
	priority?: boolean
}>()

// in the template `src` comes last: a browser may start loading as soon as it's set
const attrs = computed(() => {
	if (!props.media) return null
	return props.fit ? fittedImageAttrs(props.media, props.fit) : imageAttrs(props.media, props.sizes)
})
</script>

<template>
	<img
		v-if="media && attrs"
		:loading="eager || priority ? 'eager' : 'lazy'"
		:fetchpriority="priority ? 'high' : undefined"
		decoding="async"
		:alt="alt ?? media.alt"
		:width="attrs.width"
		:height="attrs.height"
		:sizes="attrs.sizes"
		:srcset="attrs.srcset"
		:src="attrs.src"
	/>
</template>
