import { nanoid } from 'nanoid'
import type { BlockInstance } from './web-editor/core/types'

/** A Text block without the block registry (editor code): a new post's first block, texts of old export files. */
export const textBlock = (
	text: unknown = '',
	translated: Pick<BlockInstance, 'translations' | 'translationSources'> = {},
): BlockInstance => ({ id: nanoid(), name: 'paragraph', attributes: { text }, ...translated, innerBlocks: [] })
