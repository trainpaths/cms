import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory } from 'vue-router'
import { createPublicRouter } from './router'
import { usePublicPageStore } from './store'
import { getApiPublicPagesBySlug } from '../api/sdk.gen'

vi.mock('../api/sdk.gen', () => ({
	getApiPublicPagesBySlug: vi.fn(),
	getApiPublicPosts: vi.fn(() => Promise.resolve({ data: [] })),
}))

/** Each slug's answer, given by the test. */
let answers: Record<string, (found: boolean) => void>
const assign = vi.fn()

async function start() {
	const pinia = createPinia()
	setActivePinia(pinia)
	const store = usePublicPageStore()
	store.set('home', { title: 'home' } as never)
	const router = createPublicRouter(createMemoryHistory(), pinia, (key) => key)
	await router.push('/')
	const shown = () => [router.currentRoute.value.path, store.slug, store.page?.title]
	return { router, shown }
}

const asked = (slug: string) => vi.waitFor(() => expect(answers[slug]).toBeDefined())

describe('public navigation', () => {
	beforeEach(() => {
		answers = {}
		assign.mockReset()
		vi.stubGlobal('window', { location: { assign } })
		vi.stubGlobal('document', { title: '' })
		vi.mocked(getApiPublicPagesBySlug).mockImplementation(
			((o: { path: { slug: string } }) =>
				new Promise((resolve, reject) => {
					answers[o.path.slug] = (found) =>
						found ? resolve({ data: { title: o.path.slug } }) : reject(new Error('404'))
				})) as never,
		)
	})

	it.each([true, false])('the last link clicked wins over a slower one before it (found: %s)', async (found) => {
		const { router, shown } = await start()
		const slow = router.push('/slow')
		await asked('slow')
		const fast = router.push('/fast')
		await asked('fast')
		answers.fast!(true)
		await fast
		answers.slow!(found)
		await slow
		expect(shown()).toEqual(['/fast', 'fast', 'fast'])
		expect(assign).not.toHaveBeenCalled()
	})

	it('the page shown stays until the next one is there; an unknown one is left to the server', async () => {
		const { router, shown } = await start()
		const missing = router.push('/missing')
		await asked('missing')
		expect(shown()).toEqual(['/', 'home', 'home'])
		answers.missing!(false)
		await missing
		expect(shown()).toEqual(['/', 'home', 'home'])
		expect(assign).toHaveBeenCalledWith('/missing')
	})
})
