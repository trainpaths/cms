import { beforeEach, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import type * as VueRouter from 'vue-router'
import router from './index'
import { setupInterceptors } from '../interceptors'
import { useAuthStore } from '../stores/auth'
import { client } from '../api/client.gen'

vi.mock('vue-router', async (original) => {
	const real = await original<typeof VueRouter>()
	return { ...real, createWebHistory: () => real.createMemoryHistory() }
})
const screen = vi.hoisted(() => ({ default: { render: () => null } }))
vi.mock('../views/admin/AdminLogin.vue', () => screen)
vi.mock('../views/admin/Pages.vue', () => screen)
vi.mock('../views/Dashboard.vue', () => screen)

const answer = (status: number, body: unknown = {}) =>
	new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
const session = (expiresIn: number) => ({
	accessToken: 'token',
	accessTokenExpiresAt: new Date(Date.now() + expiresIn).toISOString(),
	user: { id: 'u', email: 'a@example.com', roles: [] },
})
const refresh = vi.fn<() => Response>()

client.setConfig({ baseUrl: 'http://cms.test' })
setupInterceptors(() => {})

beforeEach(() => {
	setActivePinia(createPinia())
	useAuthStore().authType = 'staff'
	refresh.mockReset()
	vi.stubGlobal('fetch', () => Promise.resolve(refresh()))
})

it('token expired and the refresh not answered: the login screen, asked once', async () => {
	refresh.mockReturnValueOnce(answer(200, session(0)))
	await router.push('/admin/pages')
	expect(router.currentRoute.value.path).toBe('/admin/pages')

	refresh.mockClear()
	// refused after a few: a loop ends, and fails the test
	refresh.mockImplementation(() => answer(refresh.mock.calls.length > 5 ? 401 : 503))
	await router.push('/admin/posts')
	expect(router.currentRoute.value.path).toBe('/admin/login')
	expect(refresh).toHaveBeenCalledOnce()
	expect(useAuthStore().authType).toBe('staff')
})

it('signed-in staff skip the login screen', async () => {
	refresh.mockReturnValueOnce(answer(200, session(60_000)))
	await router.push('/admin/pages')
	await router.push('/admin/login')
	expect(router.currentRoute.value.path).toBe('/admin')
})
