import { shallowRef } from 'vue'

/** The rich text editor (Tiptap, a chunk of its own), null until loaded. Shared: only the first text on a canvas waits. */
export const richTextLib = shallowRef<typeof import('./richText') | null>(null)
let loading: Promise<void> | null = null

export function loadRichText(): Promise<void> {
	return (loading ??= import('./richText').then(
		(lib) => {
			richTextLib.value = lib
		},
		(err: unknown) => {
			// the next text tries again
			loading = null
			throw err
		},
	))
}
