import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useConfirm, useToast } from '@trainpaths/nb-ui'
import { postApiTranslate } from '../../../api/sdk.gen'
import { errorMessage } from '../../../api-error'
import { useEditorStore } from '../../../stores/editor'
import { useInstanceStore } from '../../../stores/instance'
import { DEFAULT_LANGUAGE } from '../../../i18n/languages'
import { blockFieldState, pageFieldState, textFields, type PageText } from '../core/translatable'
import type { RichTextNode } from '../core/types'

// limits of one POST /api/translate (TranslateController: 500 texts, 20,000 characters each, 512 KB body)
export const MAX_TEXT_LENGTH = 20_000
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

interface Translated<T> {
	/** In order; undefined = not translated */
	results: (T | undefined)[]
	/** Texts the API would refuse, never sent */
	tooLong: number
	/** Why the rest is missing: results from before it are kept (they are paid for) */
	error?: unknown
}

/** Each entry = the parts of one text: translated as a whole or not at all. */
async function translateParts(
	target: string,
	texts: string[][],
	format: 'text' | 'html',
): Promise<Translated<string[]>> {
	const fits = texts.map((parts) => parts.every((part) => part.length <= MAX_TEXT_LENGTH))
	const translated: string[] = []
	let error: unknown
	try {
		// one after the other: the API already sends each to DeepL in parallel batches
		for (const request of translateRequests(texts.filter((_, i) => fits[i]).flat()))
			translated.push(
				...(await postApiTranslate({ body: { target, texts: request, ...(format === 'html' && { format }) } }))
					.data.texts,
			)
	} catch (err: unknown) {
		error = err
	}
	let next = 0
	const results = texts.map((parts, i) => {
		if (!fits[i]) return undefined
		const own = translated.slice(next, (next += parts.length))
		return own.length === parts.length ? own : undefined
	})
	return { results, tooLong: fits.filter((ok) => !ok).length, error }
}

/** Paragraph by paragraph as HTML (bold and links stay on their words), read back through the editor's schema. */
async function translateDocs(target: string, docs: RichTextNode[]): Promise<Translated<RichTextNode | null>> {
	if (!docs.length) return { results: [], tooLong: 0 }
	const { fromHtmlParts, toHtmlParts } = await import('../editor/richText/html')
	const translated = await translateParts(target, docs.map(toHtmlParts), 'html')
	return { ...translated, results: translated.results.map((parts, i) => parts && fromHtmlParts(docs[i]!, parts)) }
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

	const available = computed(() => instance.config.machineTranslation && store.editLang !== DEFAULT_LANGUAGE.code)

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
		const fields = textFields(
			store.blocks,
			store.pageText,
			store.pageTranslations,
			missingOnly ? code : undefined,
			true,
		)
		if (!fields.length) {
			toast({ message: t('editor.deepl.nothing'), type: 'info' })
			return
		}
		running.value = true
		try {
			const plain = fields.filter((f) => !f.doc)
			const rich = fields.filter((f) => f.doc)
			const [texts, docs] = await Promise.all([
				translateParts(
					code,
					plain.map((f) => [f.source]),
					'text',
				),
				translateDocs(
					code,
					rich.map((f) => f.doc!),
				),
			])
			// the owner may have switched language or page meanwhile: apply only to the one it was asked for
			if (store.editLang !== code || store.pageId !== pageId) return
			const entries = [
				...plain.flatMap(({ blockId, key }, i) => {
					const text = texts.results[i]?.[0]
					return text ? [{ blockId, key, text }] : []
				}),
				...rich.flatMap(({ blockId, key }, i) => {
					const text = docs.results[i]
					return text ? [{ blockId, key, text }] : []
				}),
			].filter((entry) => !missingOnly || stillMissing(code, entry.blockId, entry.key))
			const failure = texts.error ?? docs.error
			const tooLong = texts.tooLong + docs.tooLong
			if (entries.length) store.applyTranslations(code, entries)
			if (entries.length || (!failure && !tooLong))
				toast({ message: t('editor.deepl.done', entries.length), type: 'success' })
			if (failure) store.errorMessage = errorMessage(failure, t('editor.deepl.failed'))
			else if (tooLong)
				store.errorMessage = t('editor.deepl.tooLong', { n: tooLong, max: MAX_TEXT_LENGTH }, tooLong)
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
