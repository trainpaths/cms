import { computed } from 'vue'
import { useEditorStore } from '../../../stores/editor'
import { DEFAULT_LANGUAGE } from '../../../i18n/languages'
import { pageFieldState } from '../core/translatable'
import type { RichTextNode } from '../core/types'

type Field = 'title' | 'metaTitle' | 'metaDescription'
const columns = { title: 'pageTitle', metaTitle: 'pageMetaTitle', metaDescription: 'pageMetaDescription' } as const

/**
 * Page title / meta in the editor's language: the default language edits the page's own field, another language
 * its translation (`store.pageTranslations`). `original` = the default's value while translating (placeholder), else ''.
 * `outdated` = translating and the default's value changed since the translation was written.
 */
export function usePageText(field: Field) {
	const store = useEditorStore()
	const translating = computed(() => store.editLang !== DEFAULT_LANGUAGE.code)
	const value = computed({
		get: () => (translating.value ? (store.pageTranslations[store.editLang]?.[field] ?? '') : store[columns[field]]),
		set: (next: string) => {
			if (translating.value) store.setPageText(store.editLang, { [field]: next })
			else store[columns[field]] = next
		},
	})
	const original = computed(() => (translating.value ? store[columns[field]] : ''))
	const outdated = computed(
		() =>
			translating.value &&
			pageFieldState(store.pageText, store.pageTranslations, field, store.editLang) === 'outdated',
	)
	return { value, original, translating, outdated }
}

/** The same for a post's rich text (null = none); written with `store.setRichText`. */
export function usePageRichText() {
	const store = useEditorStore()
	const translating = computed(() => store.editLang !== DEFAULT_LANGUAGE.code)
	const value = computed<RichTextNode | null>(() =>
		translating.value ? (store.pageTranslations[store.editLang]?.richText ?? null) : store.pageRichText,
	)
	const original = computed(() => (translating.value ? store.pageRichText : null))
	const outdated = computed(
		() =>
			translating.value &&
			pageFieldState(store.pageText, store.pageTranslations, 'richText', store.editLang) === 'outdated',
	)
	return { value, original, outdated }
}
