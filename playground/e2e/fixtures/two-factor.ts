import { createHmac } from 'node:crypto'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import type { APIRequestContext, APIResponse } from '@playwright/test'

/**
 * Authenticator app of the e2e staff accounts. Every code works once, so a login may have to wait for the next 30 s: the
 * staff fixture takes the session over from test to test instead. In a file: workers restart after a failure, and a
 * second run finds the stack's super admin already set up.
 */
type Account = { secret: string; lastStep: number; session?: string }

const FILE = fileURLToPath(new URL('../.two-factor.json', import.meta.url))
const COOKIE = 'refresh_token'
const site = process.env.PLAYWRIGHT_BASE_URL || 'http://localhost:5173'
const keyOf = (email: string) => `${site} ${email}`

const read = (): Record<string, Account> => (existsSync(FILE) ? JSON.parse(readFileSync(FILE, 'utf8')) : {})

export const account = (email: string): Account | undefined => read()[keyOf(email)]

function update(email: string, change: Partial<Account>) {
	const all = read()
	all[keyOf(email)] = { ...(all[keyOf(email)] ?? { secret: '', lastStep: 0 }), ...change }
	writeFileSync(FILE, JSON.stringify(all, null, '\t'))
}

export const saveSession = (email: string, session: string | undefined) => update(email, { session })
/** A new app: `secret` as shown in the set-up (spaces allowed). */
export const saveSecret = (email: string, secret: string) =>
	update(email, { secret: secret.replace(/\s/g, ''), lastStep: 0 })

function codeAt(secret: string, step: number): string {
	const bits = [...secret]
		.map((c) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0'))
		.join('')
	const key = Buffer.from(bits.match(/.{8}/g)!.map((byte) => parseInt(byte, 2)))
	const message = Buffer.alloc(8)
	message.writeBigInt64BE(BigInt(step))
	const hash = createHmac('sha1', key).update(message).digest()
	const number = hash.readInt32BE(hash[hash.length - 1]! & 15) & 0x7fffffff
	return String(number % 1_000_000).padStart(6, '0')
}

/** An unused code. The API takes those one step (30 s) off, so it waits only when several are needed in a row. */
export async function nextCode(email: string): Promise<string> {
	const { secret, lastStep } = account(email)!
	const now = () => Math.floor(Date.now() / 30_000)
	const step = Math.max(lastStep + 1, now())
	while (step > now() + 1) await new Promise((resolve) => setTimeout(resolve, 250))
	update(email, { lastStep: step })
	return codeAt(secret, step)
}

async function json(response: APIResponse) {
	if (!response.ok()) throw new Error(`${response.url()}: ${response.status()} ${await response.text()}`)
	return response.json()
}

/** Logs in over the API; sets 2FA up when the account has none. Returns an access token with a fresh code. */
export async function apiLogin(request: APIRequestContext, email: string, password: string): Promise<string> {
	const base = `${site}/api/auth/staff`
	const response = await request.post(`${base}/login`, { data: { email, password } })
	const { session, challenge } = await json(response)
	if (challenge) {
		if (!account(email))
			throw new Error(
				`${email} has 2FA from elsewhere: docker compose exec api dotnet api-backend.dll --reset-2fa ${email}`,
			)
		const data = { challenge, code: await nextCode(email) }
		return (await json(await request.post(`${base}/login/verify`, { data }))).accessToken
	}

	const cookie = new RegExp(`${COOKIE}=([^;]+)`).exec(response.headers()['set-cookie'] ?? '')![1]
	const headers = { Authorization: `Bearer ${session.accessToken}`, Cookie: `${COOKIE}=${cookie}` }
	saveSecret(email, (await json(await request.post(`${base}/2fa/setup`, { headers }))).secret)
	const data = { code: await nextCode(email) }
	return (await json(await request.post(`${base}/2fa/confirm`, { headers, data }))).session.accessToken
}
