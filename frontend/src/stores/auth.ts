import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import type { AuthResponse, UserInfo, StaffRegisterRequest } from '../api/types.gen'
import {
	postApiAuthCustomerRegister,
	postApiAuthCustomerLogin,
	postApiAuthCustomerLogout,
	postApiAuthCustomerRefresh,
	postApiAuthCustomerChangePassword,
	postApiAuthCustomerProfile,
	postApiAuthCustomerRequestVerification,
	postApiAuthCustomerConfirmEmail,
	postApiAuthCustomerForgotPassword,
	postApiAuthCustomerResetPassword,
	getApiAuthCustomerMe,
	postApiAuthStaffRegister,
	postApiAuthStaffLogin,
	postApiAuthStaffLogout,
	postApiAuthStaffRefresh,
	postApiAuthStaffChangePassword,
	postApiAuthStaffProfile,
	getApiAuthStaffMe,
	postApiAuthStaffLoginVerify,
	postApiAuthStaff2FaConfirm,
	postApiAuthStaff2FaVerify,
} from '../api/sdk.gen'
import { ApiError, errorMessage } from '../api-error'

export type AuthType = 'customer' | 'staff'

// Only the (non-secret) user type is persisted. The access token lives in memory and the refresh
// token in an HttpOnly cookie, so neither is readable by injected scripts.
const AUTH_TYPE_KEY = 'auth_type'

const authEndpoints = {
	customer: {
		logout: postApiAuthCustomerLogout,
		refresh: postApiAuthCustomerRefresh,
		me: getApiAuthCustomerMe,
		changePassword: postApiAuthCustomerChangePassword,
		profile: postApiAuthCustomerProfile,
	},
	staff: {
		logout: postApiAuthStaffLogout,
		refresh: postApiAuthStaffRefresh,
		me: getApiAuthStaffMe,
		changePassword: postApiAuthStaffChangePassword,
		profile: postApiAuthStaffProfile,
	},
} as const

function storage(action: (s: Storage) => void) {
	try {
		action(localStorage)
	} catch {
		// storage unavailable (private mode, blocked site data)
	}
}

/** Persisted user type of the last session (a hint: the session itself may have expired). */
export function readAuthType(): AuthType | null {
	try {
		const value = localStorage.getItem(AUTH_TYPE_KEY)
		return value === 'customer' || value === 'staff' ? value : null
	} catch {
		return null
	}
}

// Tokens were stored in localStorage by earlier versions.
storage((s) => {
	s.removeItem('auth_access_token')
	s.removeItem('auth_refresh_token')
})

export const useAuthStore = defineStore('auth', () => {
	const user = ref<UserInfo | null>(null)
	const accessToken = ref<string | null>(null)
	const accessTokenExpiresAt = ref<number | null>(null)
	const authType = ref<AuthType | null>(readAuthType())
	const error = ref<string | null>(null)
	const loading = ref(false)
	const redirectAfterLogin = ref<string | null>(null)
	/** staff login between the password and the 2FA code */
	const loginChallenge = ref<string | null>(null)
	/** critical actions work without another 2FA code until then (ms) */
	const freshCodeUntil = ref(0)

	let refreshing: Promise<boolean> | null = null

	const isAuthenticated = computed(() => !!accessToken.value)

	function hasValidAccessToken() {
		return !!accessToken.value && (accessTokenExpiresAt.value ?? Infinity) > Date.now()
	}

	function setSession(type: AuthType, response: AuthResponse) {
		accessToken.value = response.accessToken
		accessTokenExpiresAt.value = Date.parse(response.accessTokenExpiresAt)
		freshCodeUntil.value = response.freshCodeUntil ? Date.parse(response.freshCodeUntil) : 0
		user.value = response.user
		authType.value = type
		storage((s) => s.setItem(AUTH_TYPE_KEY, type))
	}

	function clearAuthData() {
		accessToken.value = null
		accessTokenExpiresAt.value = null
		freshCodeUntil.value = 0
		user.value = null
		authType.value = null
		storage((s) => s.removeItem(AUTH_TYPE_KEY))
	}

	/** Runs an API call with shared loading/error handling; resolves to whether it succeeded. */
	async function run<T>(action: () => Promise<{ data: T }>, onSuccess?: (data: T) => void): Promise<boolean> {
		error.value = null
		loading.value = true
		try {
			const { data } = await action()
			onSuccess?.(data)
			return true
		} catch (e) {
			error.value = errorMessage(e, 'An unexpected error occurred')
			return false
		} finally {
			loading.value = false
		}
	}

	function register(email: string, password: string, displayName?: string) {
		return run(
			() => postApiAuthCustomerRegister({ body: { email, password, displayName } }),
			(data) => setSession('customer', data),
		)
	}

	/** Creates a staff account (requires a super_admin session); doesn't change the current session. */
	function registerStaff(request: StaffRegisterRequest) {
		return run(() => postApiAuthStaffRegister({ body: request }))
	}

	function loginCustomer(email: string, password: string) {
		return run(
			() => postApiAuthCustomerLogin({ body: { email, password } }),
			(data) => setSession('customer', data),
		)
	}

	/** Step 1. Afterwards signed in (no 2FA yet: the set-up comes next), or `loginChallenge` waits for `verifyLogin`. */
	function loginStaff(email: string, password: string) {
		return run(
			() => postApiAuthStaffLogin({ body: { email, password } }),
			(data) => {
				loginChallenge.value = data.challenge ?? null
				if (data.session) setSession('staff', data.session)
			},
		)
	}

	/** Step 2: the code of the authenticator app or a recovery code. */
	function verifyLogin(code: string) {
		return run(
			() =>
				postApiAuthStaffLoginVerify({ body: { challenge: loginChallenge.value!, code } }).catch(
					(err: unknown) => {
						// expired or used up: back to the password
						if (err instanceof ApiError && err.status === 401) loginChallenge.value = null
						throw err
					},
				),
			(data) => {
				loginChallenge.value = null
				setSession('staff', data)
			},
		)
	}

	function cancelLogin() {
		loginChallenge.value = null
		clearError()
	}

	/**
	 * A code within the session, before critical actions; throws when it isn't accepted. Without `run`: the action that
	 * asks for the code may be one of this store's and still hold `loading`.
	 */
	async function confirmCode(code: string) {
		const { data } = await postApiAuthStaff2FaVerify({ body: { code } })
		setSession('staff', data)
	}

	/** First code of a new authenticator app; the recovery codes, or null when it failed. */
	async function enableTwoFactor(code: string): Promise<string[] | null> {
		let codes: string[] | null = null
		await run(
			() => postApiAuthStaff2FaConfirm({ body: { code } }),
			(data) => {
				setSession('staff', data.session)
				codes = data.recoveryCodes
			},
		)
		return codes
	}

	async function logout() {
		loading.value = true
		try {
			if (authType.value) await authEndpoints[authType.value].logout()
		} catch {
			// logout failure shouldn't block clearing local state
		} finally {
			clearAuthData()
			loading.value = false
		}
	}

	async function doRefresh(type: AuthType): Promise<boolean> {
		// keepalive: a reload meanwhile must not lose the answer, the old cookie is spent once the server rotated it
		const refresh = () => authEndpoints[type].refresh({ keepalive: true })
		try {
			const { data } = await refresh().catch(async (err: unknown) => {
				if (!(err instanceof ApiError && err.status === 401)) throw err
				// Another tab may have rotated the cookie at the same moment; retry once with the new one.
				await new Promise((resolve) => setTimeout(resolve, 300))
				return refresh()
			})
			setSession(type, data)
			return true
		} catch (err) {
			// offline, 429, 503 (deploy, restore): the cookie is still good, a later try gets through
			if (err instanceof ApiError && (err.status === 401 || err.status === 403)) clearAuthData()
			return false
		}
	}

	/**
	 * Exchanges the refresh cookie for a new access token; concurrent callers share one request. False with `authType`
	 * still set = the server couldn't be asked, null = it refused: signed out.
	 */
	function refreshAuth(): Promise<boolean> {
		if (!authType.value) return Promise.resolve(false)
		refreshing ??= doRefresh(authType.value).finally(() => {
			refreshing = null
		})
		return refreshing
	}

	/** True if there is a usable access token, refreshing it first when needed. */
	async function ensureSession(): Promise<boolean> {
		if (hasValidAccessToken()) return true
		return refreshAuth()
	}

	async function fetchCurrentUser() {
		const type = authType.value
		if (!type || !accessToken.value) return false
		return run(
			() => authEndpoints[type].me(),
			(data) => (user.value = data),
		)
	}

	async function changePassword(currentPassword: string, newPassword: string) {
		const type = authType.value
		if (!type) return false
		// The server revokes every session, including this one.
		return run(() => authEndpoints[type].changePassword({ body: { currentPassword, newPassword } }), clearAuthData)
	}

	async function updateProfile(displayName: string) {
		const type = authType.value
		if (!type) return false
		return run(
			() => authEndpoints[type].profile({ body: { displayName } }),
			(data) => (user.value = data),
		)
	}

	// Email verification + password reset (customer-only, no auth).

	function requestVerification(email: string) {
		return run(() => postApiAuthCustomerRequestVerification({ body: { email } }))
	}

	function confirmEmail(token: string) {
		return run(() => postApiAuthCustomerConfirmEmail({ body: { token } }))
	}

	function forgotPassword(email: string) {
		return run(() => postApiAuthCustomerForgotPassword({ body: { email } }))
	}

	function resetPassword(token: string, newPassword: string) {
		return run(() => postApiAuthCustomerResetPassword({ body: { token, newPassword } }))
	}

	function clearError() {
		error.value = null
	}

	function setRedirectAfterLogin(path: string | null) {
		redirectAfterLogin.value = path
	}

	function consumeRedirectAfterLogin(): string | null {
		const path = redirectAfterLogin.value
		redirectAfterLogin.value = null
		return path
	}

	return {
		user,
		accessToken,
		authType,
		isAuthenticated,
		error,
		loading,
		redirectAfterLogin,
		loginChallenge,
		freshCodeUntil,
		register,
		registerStaff,
		loginCustomer,
		loginStaff,
		verifyLogin,
		cancelLogin,
		confirmCode,
		enableTwoFactor,
		logout,
		fetchCurrentUser,
		refreshAuth,
		hasValidAccessToken,
		ensureSession,
		changePassword,
		updateProfile,
		requestVerification,
		confirmEmail,
		forgotPassword,
		resetPassword,
		clearError,
		clearAuthData,
		setRedirectAfterLogin,
		consumeRedirectAfterLogin,
	}
})
