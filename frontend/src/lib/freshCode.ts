import { ref } from 'vue'

/**
 * Critical actions (backup download and restore, new admins, …) need a 2FA code from the last minutes: the API refuses them
 * with this `code`, the interceptor asks through the dialog in `App.vue` and repeats the request.
 */
export const FRESH_CODE_PROBLEM = 'two_factor_required'

const open = ref(false)
let asking: Promise<boolean> | null = null
let answer: (confirmed: boolean) => void = () => {}

/** Opens the code dialog; true once a code was accepted, false when cancelled. Concurrent callers share one dialog. */
export function askForCode(): Promise<boolean> {
	asking ??= new Promise<boolean>((resolve) => {
		answer = resolve
		open.value = true
	}).finally(() => {
		asking = null
		open.value = false
	})
	return asking
}

/** For the dialog. */
export function useCodePrompt() {
	return { open, finish: (confirmed: boolean) => answer(confirmed) }
}

export async function needsFreshCode(response: Response): Promise<boolean> {
	if (response.status !== 403) return false
	const problem = (await response
		.clone()
		.json()
		.catch(() => null)) as { code?: string } | null
	return problem?.code === FRESH_CODE_PROBLEM
}
