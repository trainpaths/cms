import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useAuthStore } from './auth'
import { setupInterceptors } from '../interceptors'
import { ApiError } from '../api-error'
import { client } from '../api/client.gen'
import { getApiPages } from '../api/sdk.gen'

const answer = (status: number) => new Response('{}', { status, headers: { 'Content-Type': 'application/json' } })

describe('refreshing the session', () => {
	const onUnauthenticated = vi.fn()
	client.setConfig({ baseUrl: 'http://cms.test' })
	setupInterceptors(onUnauthenticated)
	let refresh: () => Promise<Response>

	beforeEach(() => {
		setActivePinia(createPinia())
		onUnauthenticated.mockReset()
		vi.stubGlobal('fetch', (request: Request) =>
			request.url.endsWith('/refresh') ? refresh() : Promise.resolve(answer(401)),
		)
		useAuthStore().authType = 'staff'
	})

	it.each([
		['offline', () => Promise.reject(new TypeError('Failed to fetch'))],
		['503', () => Promise.resolve(answer(503))],
		['429', () => Promise.resolve(answer(429))],
	])('%s: only the call fails, the user stays signed in', async (_, response) => {
		refresh = response
		await expect(getApiPages()).rejects.toMatchObject({ status: 401 })
		expect(useAuthStore().authType).toBe('staff')
		expect(onUnauthenticated).not.toHaveBeenCalled()
	})

	it('refused: signed out', async () => {
		refresh = () => Promise.resolve(answer(401))
		await expect(getApiPages()).rejects.toBeInstanceOf(ApiError)
		expect(useAuthStore().authType).toBeNull()
		expect(onUnauthenticated).toHaveBeenCalledOnce()
	})
})
