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

const isRichText = (field: TextField) => field.blockId === null && field.key === 'richText'

async function translateTexts(target: string, texts: string[], format: 'text' | 'html'): Promise<string[]> {
	return texts.length ? (await postApiTranslate({ body: { target, texts, ...(format === 'html' && { format }) } })).data.texts : []
}

/** Paragraph by paragraph as HTML (bold and links stay on their words), read back through the editor's schema. */
async function translateRichText(target: string, doc: RichTextNode): Promise<RichTextNode | null> {
	const { fromHtmlParts, toHtmlParts } = await import('../editor/richText/html')
	return fromHtmlParts(doc, await translateTexts(target, toHtmlParts(doc), 'html'))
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
			const plain = fields.filter((f) => !isRichText(f))
			const doc = fields.some(isRichText) ? store.pageRichText : null
			const [texts, richText] = await Promise.all([
				translateTexts(code, plain.map((f) => f.source), 'text'),
				doc && translateRichText(code, doc),
			])
			// the owner may have switched language or page meanwhile: apply only to the one it was asked for
			if (store.editLang !== code || store.pageId !== pageId) return
			const entries = [
				...plain.map((field, i) => ({ blockId: field.blockId, key: field.key, text: texts[i] ?? '' })),
				...(richText ? [{ blockId: null, key: 'richText', text: richText }] : []),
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
