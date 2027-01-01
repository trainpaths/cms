import type { BackupInfo } from '../api/types.gen'
import { ApiError } from '../api-error'
import { askForCode, FRESH_CODE_PROBLEM } from './freshCode'
import { useAuthStore } from '../stores/auth'

/**
 * Uploads a backup archive with progress (fetch can't report upload progress, so XHR instead of the generated
 * client). Archives can be gigabytes: nginx and the API stream them to disk.
 */
export async function uploadBackup(file: File, onProgress: (fraction: number) => void): Promise<BackupInfo> {
	const auth = useAuthStore()
	if (!(await auth.ensureSession())) throw new ApiError('Session expired, log in again.', 401)
	// ask first (the API refuses it only after the whole file was sent); a margin for the time the upload starts in
	if (auth.freshCodeUntil < Date.now() + 30_000 && !(await askForCode())) throw codeRequired()
	try {
		return await send(file, onProgress)
	} catch (err) {
		// the sessions were ended in another tab (new phone): this one goes on with a new token
		if (err instanceof ApiError && err.status === 401 && (await auth.refreshAuth())) return send(file, onProgress)
		// the clocks differ: the API says the code is too old
		if (!(err instanceof ApiError && err.message === FRESH_CODE_PROBLEM)) throw err
		if (!(await askForCode())) throw codeRequired()
		return send(file, onProgress)
	}
}

const codeRequired = () => new ApiError('Enter a code from your authenticator app to do this.', 403)

function send(file: File, onProgress: (fraction: number) => void): Promise<BackupInfo> {
	const auth = useAuthStore()
	const form = new FormData()
	form.append('file', file)
	return new Promise((resolve, reject) => {
		const xhr = new XMLHttpRequest()
		xhr.open('POST', '/api/backups/upload')
		xhr.setRequestHeader('Authorization', `Bearer ${auth.accessToken}`)
		xhr.responseType = 'json'
		xhr.upload.onprogress = (e) => {
			if (e.lengthComputable) onProgress(e.loaded / e.total)
		}
		xhr.onload = () => {
			if (xhr.status >= 200 && xhr.status < 300) return resolve(xhr.response as BackupInfo)
			const problem = (xhr.response ?? {}) as { detail?: string; title?: string; code?: string }
			if (problem.code === FRESH_CODE_PROBLEM) return reject(new ApiError(FRESH_CODE_PROBLEM, xhr.status))
			const message =
				xhr.status === 413
					? 'The file is larger than the server accepts.'
					: (problem.detail ?? problem.title ?? `Upload failed (${xhr.status})`)
			reject(new ApiError(message, xhr.status))
		}
		xhr.onerror = () => reject(new ApiError('Network error', 0))
		xhr.send(form)
	})
}

export function formatBytes(bytes: number, tag?: string): string {
	const fixed = (value: number, digits: number) =>
		value.toLocaleString(tag ?? 'en', { minimumFractionDigits: digits, maximumFractionDigits: digits })
	if (bytes < 1024 * 1024) return `${fixed(Math.max(1, Math.round(bytes / 1024)), 0)} KB`
	if (bytes < 1024 * 1024 * 1024) return `${fixed(bytes / 1024 / 1024, 1)} MB`
	return `${fixed(bytes / 1024 / 1024 / 1024, 2)} GB`
}
