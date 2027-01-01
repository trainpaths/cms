import { client } from './api/client.gen'
import { toApiError } from './api-error'
import { needsFreshCode } from './lib/freshCode'
import { useAuthStore } from './stores/auth'

// These answer 401 for bad credentials/cookies; refreshing and retrying them makes no sense
// (and retrying refresh itself would deadlock on the shared refresh promise).
const NO_REFRESH = /\/api\/auth\/(customer|staff)\/(login|login\/verify|register|refresh|logout)$/

// fetch() consumes the request body, so keep a copy to replay after a refresh.
const replayable = new WeakMap<Request, Request>()

/**
 * Bearer token, refresh-and-replay on 401, `ApiError`s. `onUnauthenticated` runs when the server refuses the refresh
 * too (session gone, auth already cleared): the app sends the user to its login screen. `askForCode` (admin): called when
 * the API wants a fresh 2FA code; true = entered, the request is repeated.
 */
export function setupInterceptors(onUnauthenticated: () => void, askForCode?: () => Promise<boolean>) {
	client.interceptors.request.use((request) => {
		const token = useAuthStore().accessToken
		if (token) request.headers.set('Authorization', `Bearer ${token}`)
		replayable.set(request, request.clone())
		return request
	})

	function repeat(original: Request): Promise<Response> {
		// a clone: one request may be repeated twice (new session, then a code)
		const request = replayable.get(original)!.clone()
		request.headers.set('Authorization', `Bearer ${useAuthStore().accessToken}`)
		return fetch(request)
	}

	client.interceptors.response.use(async (response, request) => {
		const answer = await withSession(response, request)
		return askForCode && (await needsFreshCode(answer)) && (await askForCode()) ? repeat(request) : answer
	})

	async function withSession(response: Response, request: Request): Promise<Response> {
		if (response.status !== 401 || NO_REFRESH.test(new URL(request.url).pathname)) {
			return response
		}

		const authStore = useAuthStore()
		if (await authStore.refreshAuth()) return repeat(request)

		// refresh didn't get through: maybe still signed in, only this call fails
		if (authStore.authType) return response

		authStore.clearAuthData()
		onUnauthenticated()
		return response
	}

	client.interceptors.error.use(toApiError)
}
