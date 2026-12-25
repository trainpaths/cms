/** Shortest new passwords, as in the API (`PasswordMinLength`). */
export const STAFF_PASSWORD_MIN = 12
export const CUSTOMER_PASSWORD_MIN = 8

// 32 characters (no l/o/0/1): 5 random bits each, no modulo bias
const ALPHABET = 'abcdefghijkmnpqrstuvwxyz23456789'

/** Random password for an account someone else will use: 80 bits, readable aloud (`abcd-efgh-jkmn-pqrs`). */
export function generatePassword(): string {
	const chars = [...crypto.getRandomValues(new Uint8Array(16))].map((byte) => ALPHABET[byte & 31])
	return chars.join('').replace(/(.{4})(?=.)/g, '$1-')
}
