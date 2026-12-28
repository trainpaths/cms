import { getBlockType } from './blockRegistry'
import type { BlockInstance } from './types'

/**
 * Whether a block type may sit directly in another one (null = top level): the child's `parent` and the container's
 * `allowedBlocks` both count. The one place for this rule: inserters, sidebar clicks and drag & drop ask here.
 */
export function canNest(name: string, parentName: string | null): boolean {
	const required = getBlockType(name)?.parent
	if (!parentName) return !required?.length
	if (required?.length && !required.includes(parentName)) return false
	const allowed = getBlockType(parentName)?.allowedBlocks
	return !allowed?.length || allowed.includes(name)
}

/** Whether `id` is somewhere below `block`. */
export function hasDescendant(block: BlockInstance, id: string): boolean {
	return block.innerBlocks.some((child) => child.id === id || hasDescendant(child, id))
}
