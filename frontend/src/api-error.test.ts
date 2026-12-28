import { expect, it } from 'vitest'
import { toApiError } from './api-error'

it('413 names no size: every endpoint has its own', () => {
	expect(toApiError('', new Response(null, { status: 413 })).message).toBe('The request is too large.')
})
