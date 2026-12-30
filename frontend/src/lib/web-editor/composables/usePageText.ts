import { computed } from 'vue'
import { nanoid } from 'nanoid'
import { useEditorStore } from '../../../stores/editor'
import { DEFAULT_LANGUAGE } from '../../../i18n/languages'
import { pageFieldState } from '../core/translatable'

type Field = 'title' | 'metaTitle' | 'metaDescription'
const columns = { title: 'pageTitle', metaTitle: 'pageMetaTitle', metaDescription: 'pageMetaDescription' } as const

/**
 * Page title / meta in the editor's language: the default language edits the page's own field, another language
 * its translation (`store.pageTranslations`). `original` = the default's value while translating (placeholder), else ''.
 * `outdated` = translating and the default's value changed since the translation was written.
 * `startStep` = the field's `@focus`: what is typed until the next one is a single undo step.
 */
export function usePageText(field: Field) {
	const store = useEditorStore()
	const translating = computed(() => store.editLang !== DEFAULT_LANGUAGE.code)
	let step = nanoid()
	const startStep = () => void (step = nanoid())
	const value = computed({
		get: () =>
			translating.value ? (store.pageTranslations[store.editLang]?.[field] ?? '') : store[columns[field]],
		set: (next: string) => store.setPageText(store.editLang, { [field]: next }, `${step}:${store.editLang}`),
	})
	const original = computed(() => (translating.value ? store[columns[field]] : ''))
	const outdated = computed(
		() =>
			translating.value &&
			pageFieldState(store.pageText, store.pageTranslations, field, store.editLang) === 'outdated',
	)
	return { value, original, translating, outdated, startStep }
}
