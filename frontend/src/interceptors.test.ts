import { beforeEach, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { client } from './api/client.gen'
import { postApiStaffByIdPassword } from './api/sdk.gen'
import { setupInterceptors } from './interceptors'
import { useAuthStore } from './stores/auth'

const json = (status: number, body: object) =>
	new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/problem+json' } })

const askForCode = vi.fn<() => Promise<boolean>>()
client.setConfig({ baseUrl: 'http://cms.test' })
setupInterceptors(() => {}, askForCode)

const sent: { token: string | null; body: string }[] = []
let answers: Response[]
const setPassword = () => postApiStaffByIdPassword({ path: { id: 'x' }, body: { password: 'new' } })

beforeEach(() => {
	setActivePinia(createPinia())
	useAuthStore().accessToken = 'old'
	askForCode.mockReset()
	sent.length = 0
	vi.stubGlobal('fetch', async (request: Request) => {
		sent.push({ token: request.headers.get('Authorization'), body: await request.text() })
		return answers.shift()!
	})
})

it('asks for a code when the API wants one, then repeats the request with the new token', async () => {
	answers = [json(403, { code: 'two_factor_required' }), json(200, { id: 'x' })]
	askForCode.mockImplementation(() => {
		useAuthStore().accessToken = 'fresh'
		return Promise.resolve(true)
	})
	expect((await setPassword()).data).toEqual({ id: 'x' })
	expect(sent).toEqual([
		{ token: 'Bearer old', body: '{"password":"new"}' },
		{ token: 'Bearer fresh', body: '{"password":"new"}' },
	])
})

it('cancelled: the call fails with what the API said', async () => {
	answers = [json(403, { code: 'two_factor_required', detail: 'Enter a code.' })]
	askForCode.mockResolvedValue(false)
	await expect(setPassword()).rejects.toMatchObject({ status: 403, message: 'Enter a code.' })
	expect(sent).toHaveLength(1)
})

it('any other 403 asks for nothing', async () => {
	answers = [new Response(null, { status: 403 })]
	await expect(setPassword()).rejects.toMatchObject({ status: 403 })
	expect(askForCode).not.toHaveBeenCalled()
})
