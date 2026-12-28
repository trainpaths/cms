import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { MAX_TEXT_LENGTH, translateRequests, useMachineTranslation } from './useMachineTranslation'
import { useEditorStore } from '../../../stores/editor'
import { useInstanceStore } from '../../../stores/instance'
import { registerAllBlocks } from '../core/blockTypes'
import { postApiTranslate } from '../../../api/sdk.gen'
import type { RichTextNode } from '../core/types'

vi.mock('../../../api/sdk.gen', () => ({
	getApiPagesById: vi.fn(),
	putApiPagesById: vi.fn(),
	postApiTranslate: vi.fn(),
}))
vi.mock('vue-i18n', async (original) => ({
	...(await original<typeof import('vue-i18n')>()),
	useI18n: () => ({ t: (key: string) => key }),
}))
const toast = vi.fn()
vi.mock('@trainpaths/nb-ui', async (original) => ({
	...(await original<typeof import('@trainpaths/nb-ui')>()),
	useToast: () => ({ toast }),
	useConfirm: () => ({ confirm: async () => true }),
}))

// the real one needs a DOM (e2e: rich-text.spec.ts); here a paragraph's part = `<text>`
const paragraph = (text: string): RichTextNode => ({ type: 'paragraph', content: [{ type: 'text', text }] })
const doc = (...texts: string[]): RichTextNode => ({ type: 'doc', content: texts.map(paragraph) })
vi.mock('../editor/richText/html', () => ({
	toHtmlParts: (d: RichTextNode) => d.content!.map((p) => `<${p.content![0]!.text}>`),
	fromHtmlParts: (_: RichTextNode, parts: string[]) => doc(...parts),
}))

registerAllBlocks()

// resolves when the test says so: lets it change the store while the request runs
function pendingTranslation() {
	let answer!: (texts: string[]) => void
	vi.mocked(postApiTranslate).mockImplementationOnce(
		() =>
			new Promise((resolve) => {
				answer = (texts) => resolve({ data: { texts } } as never)
			}) as never,
	)
	return (texts: string[]) => answer(texts)
}

function load() {
	const store = useEditorStore()
	store.pageId = 'p1'
	store.pageTitle = 'About'
	store.setBlocks([
		{ id: 'a', name: 'paragraph', attributes: { text: 'One' }, innerBlocks: [] },
		{ id: 'b', name: 'paragraph', attributes: { text: 'Two' }, innerBlocks: [] },
	])
	store.editLang = 'de'
	useInstanceStore().config.machineTranslation = true
	return store
}

describe('useMachineTranslation', () => {
	beforeEach(() => {
		setActivePinia(createPinia())
		vi.mocked(postApiTranslate).mockReset()
		toast.mockReset()
	})

	it('fills every missing field of the edited language', async () => {
		const store = load()
		const answer = pendingTranslation()
		const running = useMachineTranslation().translateMissing()
		answer(['Über', 'Eins', 'Zwei'])
		await running
		expect(vi.mocked(postApiTranslate).mock.calls[0]![0]!.body).toEqual({
			target: 'de',
			texts: ['About', 'One', 'Two'],
		})
		expect(store.pageTranslations.de!.title).toBe('Über')
		expect(store.findBlockById('a')!.translations!.de).toEqual({ text: 'Eins' })
	})

	it('keeps what the owner typed while the request ran', async () => {
		const store = load()
		const answer = pendingTranslation()
		const running = useMachineTranslation().translateMissing()
		store.updateBlockTranslation('b', 'de', { text: 'Mein Text' })
		answer(['Über', 'Eins', 'Zwei'])
		await running
		expect(store.findBlockById('a')!.translations!.de).toEqual({ text: 'Eins' })
		expect(store.findBlockById('b')!.translations!.de).toEqual({ text: 'Mein Text' })
	})

	it('drops the result when the page changed meanwhile', async () => {
		const store = load()
		const answer = pendingTranslation()
		const running = useMachineTranslation().translateMissing()
		store.pageId = 'p2' // same language, another page
		answer(['Über', 'Eins', 'Zwei'])
		await running
		expect(store.findBlockById('a')!.translations).toBeUndefined()
		expect(toast).not.toHaveBeenCalled()
	})

	it('a failure lands in the editor error', async () => {
		const store = load()
		vi.mocked(postApiTranslate).mockRejectedValueOnce(new Error('down'))
		await useMachineTranslation().translateMissing()
		expect(store.errorMessage).toBeTruthy()
		expect(store.findBlockById('a')!.translations).toBeUndefined()
	})

	it('sends documents paragraph by paragraph as HTML, results go back to their block', async () => {
		const store = load()
		store.updateBlockAttributes('a', { text: doc('One', 'Two') })
		store.addBlock({ id: 'c', name: 'paragraph', attributes: { text: doc('Three') }, innerBlocks: [] })
		vi.mocked(postApiTranslate).mockImplementation((async ({ body }: { body: { texts: string[] } }) => ({
			data: { texts: body.texts.map((text) => text.toUpperCase()) },
		})) as never)
		await useMachineTranslation().translateMissing()
		expect(vi.mocked(postApiTranslate).mock.calls.map(([options]) => options!.body)).toEqual([
			{ target: 'de', texts: ['About', 'Two'] },
			{ target: 'de', texts: ['<One>', '<Two>', '<Three>'], format: 'html' },
		])
		expect(store.findBlockById('a')!.translations!.de!.text).toEqual(doc('<ONE>', '<TWO>'))
		expect(store.findBlockById('b')!.translations!.de!.text).toBe('TWO')
		expect(store.findBlockById('c')!.translations!.de!.text).toEqual(doc('<THREE>'))
		store.undo() // all of it is one step
		for (const id of ['a', 'b', 'c']) expect(store.findBlockById(id)!.translations).toBeUndefined()
	})

	it('skips a text with a too long paragraph, says so, translates the rest', async () => {
		const store = load()
		store.updateBlockAttributes('a', { text: doc('Short', 'x'.repeat(MAX_TEXT_LENGTH)) }) // + `<>` of the mock
		store.updateBlockAttributes('b', { text: doc('Two') })
		vi.mocked(postApiTranslate).mockImplementation((async ({ body }: { body: { texts: string[] } }) => ({
			data: { texts: body.texts.map((text) => text.toUpperCase()) },
		})) as never)
		await useMachineTranslation().translateMissing()
		expect(vi.mocked(postApiTranslate).mock.calls.map(([options]) => options!.body!.texts)).toEqual([
			['About'],
			['<Two>'],
		])
		expect(store.findBlockById('a')!.translations).toBeUndefined()
		expect(store.findBlockById('b')!.translations!.de!.text).toEqual(doc('<TWO>'))
		expect(store.errorMessage).toBe('editor.deepl.tooLong')
	})

	it('a failed request keeps what the ones before it returned, whole texts only', async () => {
		const store = load()
		const words = Array.from({ length: 499 }, (_, i) => `w${i}`)
		store.updateBlockAttributes('a', { text: doc(...words) })
		store.updateBlockAttributes('b', { text: doc('Two', 'Three') }) // half of it in the second request
		vi.mocked(postApiTranslate).mockImplementation((async ({ body }: { body: { texts: string[] } }) => {
			if (body.texts.includes('<Three>')) throw new Error('quota')
			return { data: { texts: body.texts } }
		}) as never)
		await useMachineTranslation().translateMissing()
		expect(store.pageTranslations.de!.title).toBe('About')
		expect(store.findBlockById('a')!.translations!.de!.text).toEqual(doc(...words.map((word) => `<${word}>`)))
		expect(store.findBlockById('b')!.translations).toBeUndefined()
		expect(store.errorMessage).toBeTruthy()
		expect(toast).toHaveBeenCalledOnce()
	})

	it('splits what the API would refuse: 500 texts, 512 KB', () => {
		const many = Array.from({ length: 1001 }, (_, i) => `t${i}`)
		expect(translateRequests(many).map((r) => r.length)).toEqual([500, 500, 1])
		const long = Array.from({ length: 100 }, () => 'ü'.repeat(9000))
		const requests = translateRequests(long)
		expect(requests.length).toBeGreaterThan(1)
		for (const request of requests)
			expect(new TextEncoder().encode(JSON.stringify(request)).length).toBeLessThan(500_000)
		expect(requests.flat()).toEqual(long)
		expect(translateRequests([])).toEqual([])
	})
})
