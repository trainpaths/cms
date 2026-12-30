import { computed, ref, type Ref } from 'vue'
import { findBlock } from '../lib/web-editor/core/nesting'
import type { BlockInstance, PageTextTranslation } from '../lib/web-editor/core/types'

/** Page settings saved with the content: part of every history snapshot and of the unsaved check. */
export interface PageSettings {
	title: string
	metaTitle: string
	metaDescription: string
	translations: Record<string, PageTextTranslation>
	heroMediaId: string | null
	fields: Record<string, string>
}

interface HistoryEntry {
	/** Edits of the same group that follow each other are one step (typing in a text). */
	group?: string
	blocks: BlockInstance[]
	page: PageSettings
}

const MAX_ENTRIES = 50

export function cloneBlocks(list: BlockInstance[]): BlockInstance[] {
	return JSON.parse(JSON.stringify(list))
}

/**
 * Undo/redo of the editor store: snapshots of the blocks and page settings it is given, the first = the page as loaded.
 * Only reads and writes these two; saving is the store's business.
 */
export function createEditorHistory(blocks: Ref<BlockInstance[]>, pageSettings: Ref<PageSettings>) {
	const entries = ref<HistoryEntry[]>([])
	const index = ref(-1)

	const canUndo = computed(() => index.value > 0)
	const canRedo = computed(() => index.value < entries.value.length - 1)

	function snapshot(): HistoryEntry {
		return { blocks: cloneBlocks(blocks.value), page: pageSettings.value }
	}

	/** Starts over with the state on screen (a page was loaded). */
	function reset(): void {
		entries.value = [snapshot()]
		index.value = 0
	}

	function clear(): void {
		entries.value = []
		index.value = -1
	}

	/** Records the state after a change. `edited`: the only block a grouped edit changed, none = page settings. */
	function push(group?: string, edited?: BlockInstance): void {
		const last = entries.value[index.value]
		if (group && last?.group === group && !canRedo.value) {
			// typing: copy that block, not the whole page per keystroke
			const copy = edited && findBlock(edited.id, last.blocks)
			if (copy) {
				const [own] = cloneBlocks([{ ...edited, innerBlocks: [] }])
				copy.parent[copy.index] = { ...own!, innerBlocks: copy.block.innerBlocks }
			} else if (edited) last.blocks = cloneBlocks(blocks.value)
			last.page = pageSettings.value
			return
		}
		entries.value = [...entries.value.slice(0, index.value + 1), { ...(group && { group }), ...snapshot() }].slice(
			-MAX_ENTRIES,
		)
		index.value = entries.value.length - 1
	}

	function goTo(target: number): void {
		index.value = target
		const { blocks: list, page } = entries.value[target]!
		blocks.value = cloneBlocks(list)
		pageSettings.value = page
	}

	/** False: no step to take back. */
	function undo(): boolean {
		if (!canUndo.value) return false
		goTo(index.value - 1)
		return true
	}

	function redo(): boolean {
		if (!canRedo.value) return false
		goTo(index.value + 1)
		return true
	}

	return { canUndo, canRedo, reset, clear, push, undo, redo }
}
