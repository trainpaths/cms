import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { uploadBackup } from './backupUpload'
import { useCodePrompt } from './freshCode'
import { useAuthStore } from '../stores/auth'

type Answer = { status: number; body?: object }

const MINUTE = 60_000
const staleCode: Answer = { status: 403, body: { code: 'two_factor_required' } }

describe('uploading a backup', () => {
	let answers: Answer[]
	let tokens: string[]
	const file = new File(['x'], 'backup.zip')

	beforeEach(() => {
		setActivePinia(createPinia())
		tokens = []
		vi.stubGlobal(
			'XMLHttpRequest',
			class {
				upload = {}
				status = 0
				response: object | null = null
				onload = () => {}
				open() {}
				setRequestHeader(_: string, value: string) {
					tokens.push(value)
				}
				send() {
					const { status, body } = answers.shift()!
					this.status = status
					this.response = body ?? {}
					queueMicrotask(() => this.onload())
				}
			},
		)
		const auth = useAuthStore()
		auth.accessToken = 'old'
		auth.freshCodeUntil = Date.now() + 10 * MINUTE
	})

	/** The session of the cookie, whose last code is valid until then. */
	function refreshTo(freshCodeUntil: number) {
		const auth = useAuthStore()
		return vi.spyOn(auth, 'refreshAuth').mockImplementation(() => {
			auth.accessToken = 'new'
			auth.freshCodeUntil = freshCodeUntil
			return Promise.resolve(true)
		})
	}

	async function enterCode() {
		const { open, finish } = useCodePrompt()
		await vi.waitFor(() => expect(open.value).toBe(true))
		useAuthStore().freshCodeUntil = Date.now() + 10 * MINUTE
		finish(true)
	}

	it('goes on with a new token when the session was ended elsewhere', async () => {
		answers = [{ status: 401 }, { status: 200, body: { name: 'b' } }]
		refreshTo(Date.now() + 10 * MINUTE)
		await expect(uploadBackup(file, () => {})).resolves.toEqual({ name: 'b' })
		expect(tokens).toEqual(['Bearer old', 'Bearer new'])
	})

	it('asks for a code before sending again when the new session has no fresh one', async () => {
		answers = [{ status: 401 }, { status: 200 }]
		refreshTo(Date.now() - MINUTE)
		const upload = uploadBackup(file, () => {})
		await enterCode()
		await upload
		expect(tokens).toHaveLength(2)
	})

	it('asks for a code when the API wants one after the refresh', async () => {
		answers = [{ status: 401 }, staleCode, { status: 200 }]
		refreshTo(Date.now() + 10 * MINUTE)
		const upload = uploadBackup(file, () => {})
		await enterCode()
		await upload
		expect(tokens).toHaveLength(3)
	})

	it('fails when the refresh is refused', async () => {
		answers = [{ status: 401 }]
		vi.spyOn(useAuthStore(), 'refreshAuth').mockResolvedValue(false)
		await expect(uploadBackup(file, () => {})).rejects.toMatchObject({ status: 401 })
	})
})
