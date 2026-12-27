import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useConfirm, useToast } from '@trainpaths/nb-ui'
import { postApiTranslate } from '../../../api/sdk.gen'
import { errorMessage } from '../../../api-error'
import { useEditorStore } from '../../../stores/editor'
import { useInstanceStore } from '../../../stores/instance'
import { DEFAULT_LANGUAGE } from '../../../i18n/languages'
import { blockFieldState, pageFieldState, textFields, type PageText, type TextField } from '../core/translatable'
import type { RichTextNode } from '../core/types'

// limits of one POST /api/translate (TranslateController: 500 texts, 512 KB body)
const MAX_TEXTS = 500
const MAX_BYTES = 400_000

/** `texts` in requests the API accepts, in order. */
export function translateRequests(texts: string[]): string[][] {
	const requests: string[][] = []
	const encoder = new TextEncoder()
	let bytes = 0
	for (const text of texts) {
		const size = encoder.encode(JSON.stringify(text)).length + 1
		const current = requests.at(-1)
		if (!current || current.length === MAX_TEXTS || bytes + size > MAX_BYTES) {
			requests.push([text])
			bytes = size
		} else {
			current.push(text)
			bytes += size
		}
	}
	return requests
}

async function translateTexts(target: string, texts: string[], format: 'text' | 'html'): Promise<string[]> {
	const translated: string[] = []
	// one after the other: the API already sends each to DeepL in parallel batches
	for (const request of translateRequests(texts))
		translated.push(
			...(await postApiTranslate({ body: { target, texts: request, ...(format === 'html' && { format }) } })).data.texts,
		)
	return translated
}

/** Paragraph by paragraph as HTML (bold and links stay on their words), read back through the editor's schema. */
async function translateDocs(target: string, docs: RichTextNode[]): Promise<(RichTextNode | null)[]> {
	if (!docs.length) return []
	const { fromHtmlParts, toHtmlParts } = await import('../editor/richText/html')
	const parts = docs.map(toHtmlParts)
	const translated = await translateTexts(target, parts.flat(), 'html')
	let next = 0
	return docs.map((doc, i) => fromHtmlParts(doc, translated.slice(next, (next += parts[i]!.length))))
}

// one request at a time across the editor (header hint + Page tab)
const running = ref(false)

/**
 * DeepL pre-fill of the edited language (`store.editLang`): `translateMissing` sends the default-language text of
 * every untranslated or outdated field, `retranslateAll` (after a confirm) every field. Results land in the working copy as one
 * undo step; the owner reviews, saves and publishes as usual. `available` = the site has a key and a non-default
 * language is being edited.
 */
export function useMachineTranslation() {
	const store = useEditorStore()
	const instance = useInstanceStore()
	const { t } = useI18n()
	const { toast } = useToast()
	const { confirm } = useConfirm()

	const available = computed(
		() => instance.config.machineTranslation && store.editLang !== DEFAULT_LANGUAGE.code,
	)

	// a post's text is a page field: only its source is in the list
	const docOf = (field: TextField) =>
		field.doc ?? (field.blockId === null && field.key === 'richText' ? store.pageRichText : null)

	// still untranslated or outdated now (the owner may have typed one while the request ran)
	function stillMissing(code: string, blockId: string | null, key: string): boolean {
		if (blockId !== null) {
			const block = store.findBlockById(blockId)
			return !!block && blockFieldState(block, key, code) !== 'ok'
		}
		return pageFieldState(store.pageText, store.pageTranslations, key as keyof PageText, code) !== 'ok'
	}

	async function run(missingOnly: boolean): Promise<void> {
		if (running.value || !available.value) return
		const code = store.editLang
		const pageId = store.pageId
		const fields = textFields(store.blocks, store.pageText, store.pageTranslations, missingOnly ? code : undefined, true)
		if (!fields.length) {
			toast({ message: t('editor.deepl.nothing'), type: 'info' })
			return
		}
		running.value = true
		try {
			const plain = fields.filter((f) => !docOf(f))
			const rich = fields.filter(docOf)
			const [texts, docs] = await Promise.all([
				translateTexts(code, plain.map((f) => f.source), 'text'),
				translateDocs(code, rich.map((f) => docOf(f)!)),
			])
			// the owner may have switched language or page meanwhile: apply only to the one it was asked for
			if (store.editLang !== code || store.pageId !== pageId) return
			const entries = [
				...plain.map((field, i) => ({ blockId: field.blockId, key: field.key, text: texts[i] ?? '' })),
				...rich.flatMap(({ blockId, key }, i) => (docs[i] ? [{ blockId, key, text: docs[i] }] : [])),
			].filter((entry) => !missingOnly || stillMissing(code, entry.blockId, entry.key))
			store.applyTranslations(code, entries)
			toast({ message: t('editor.deepl.done', entries.length), type: 'success' })
		} catch (err: unknown) {
			store.errorMessage = errorMessage(err, t('editor.deepl.failed'))
		} finally {
			running.value = false
		}
	}

	async function retranslateAll(): Promise<void> {
		const ok = await confirm({
			title: t('editor.deepl.retranslateTitle'),
			message: t('editor.deepl.retranslateMessage'),
			confirmText: t('editor.deepl.retranslate'),
			cancelText: t('common.cancel'),
			danger: true,
		})
		if (ok) await run(false)
	}

	return { available, running, translateMissing: () => run(true), retranslateAll }
}
