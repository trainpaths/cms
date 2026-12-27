import { computed } from 'vue'
import type { BlockInstance } from '../../core/types'
import { useEditorStore } from '../../../../stores/editor'
import { widthPercent } from './width'

/**
 * Writable computed over the image `width` attribute, normalised to a percent number. Editor only: apart from
 * `width.ts`, which every visitor downloads with the image view.
 */
export function useImageWidth(block: () => BlockInstance) {
	const store = useEditorStore()
	return computed({
		get: () => widthPercent(block().attributes.width),
		set: (value: number) => store.updateBlockAttributes(block().id, { width: widthPercent(value) }),
	})
}
