import { expect, test } from 'vitest'
import { generatePassword } from './password'

test('generates distinct, readable passwords the API accepts', () => {
	const passwords = Array.from({ length: 50 }, generatePassword)
	for (const password of passwords) expect(password).toMatch(/^([a-km-np-z2-9]{4}-){3}[a-km-np-z2-9]{4}$/)
	expect(new Set(passwords).size).toBe(50)
})
