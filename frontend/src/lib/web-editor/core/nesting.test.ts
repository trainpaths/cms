import { beforeAll, expect, it } from 'vitest'
import { registerBlockType } from './blockRegistry'
import { canNest, hasDescendant } from './nesting'
import type { BlockInstance, BlockType } from './types'

const type = (name: string, rules: Partial<BlockType> = {}) => ({ name, attributes: {}, ...rules }) as BlockType

beforeAll(() => {
	registerBlockType(type('text'))
	registerBlockType(type('list', { allowedBlocks: ['item'] }))
	registerBlockType(type('item', { parent: ['list'] }))
	registerBlockType(type('columns'))
})

it.each([
	['text', null, true],
	['item', null, false],
	['item', 'list', true],
	['text', 'list', false],
	['text', 'columns', true],
	// a container without `allowedBlocks` takes anything but blocks that need another parent
	['item', 'columns', false],
])('%s in %s: %s', (name, parent, allowed) => {
	expect(canNest(name, parent)).toBe(allowed)
})

it('finds blocks at any depth, not the block itself', () => {
	const block = (id: string, ...innerBlocks: BlockInstance[]) => ({
		id,
		name: 'columns',
		attributes: {},
		innerBlocks,
	})
	const tree = block('a', block('b', block('c')))
	expect(hasDescendant(tree, 'c')).toBe(true)
	expect(hasDescendant(tree, 'a')).toBe(false)
})
