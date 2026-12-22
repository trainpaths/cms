import { onMounted, onUnmounted } from 'vue'
import { useSelection } from './useSelection'
import { useEditorStore } from '../../../stores/editor'

export function useKeyboardNav() {
	const store = useEditorStore()
	const { selectPrev, selectNext, selectParent, selectFirstChild, clear } = useSelection()

	function handleKeydown(e: KeyboardEvent) {
		// confirm dialogs etc.: focus is on their buttons, Backspace must not delete the block
		if ((e.target as HTMLElement)?.closest?.('[role="dialog"], [role="alertdialog"]')) return

		// a post's rich text (+ its toolbar), any contenteditable: arrows, Backspace and undo are the text's
		const target = e.target as HTMLElement | null
		const ownKeys = !!target?.isContentEditable || !!target?.closest?.('[data-own-keys]')

		if (e.ctrlKey || e.metaKey) {
			// Shift turns 'z' into 'Z'; Ctrl+Y is the Windows redo
			const key = e.key.toLowerCase()
			// also in inputs: replaces the browser's "save page as"
			if (key === 's') {
				e.preventDefault()
				store.savePage()
				return
			}
			if (!ownKeys && (key === 'z' || key === 'y')) {
				e.preventDefault()
				if (key === 'y' || e.shiftKey) {
					store.redo()
				} else {
					store.undo()
				}
				return
			}
		}

		if (ownKeys) return
		const tag = (e.target as HTMLElement)?.tagName
		if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return

		switch (e.key) {
			case 'ArrowUp':
				e.preventDefault()
				selectPrev()
				break
			case 'ArrowDown':
				e.preventDefault()
				selectNext()
				break
			case 'ArrowLeft':
				e.preventDefault()
				selectParent()
				break
			case 'ArrowRight':
				e.preventDefault()
				selectFirstChild()
				break
			case 'Escape':
				clear()
				break
			case 'Delete':
			case 'Backspace':
				if (store.selectedBlockId) {
					e.preventDefault()
					const id = store.selectedBlockId
					selectPrev()
					store.removeBlock(id)
				}
				break
		}
	}

	onMounted(() => {
		document.addEventListener('keydown', handleKeydown)
	})

	onUnmounted(() => {
		document.removeEventListener('keydown', handleKeydown)
	})
}
