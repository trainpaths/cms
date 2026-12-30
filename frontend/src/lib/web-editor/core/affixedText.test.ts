import { describe, expect, it } from 'vitest'
import { readAffixed } from './affixedText'

/** Types `keys` one by one where the caret is, as TextField does: the affixes come back after each. */
function type(text: string, caretInField: number, keys: string): string {
	let caret = caretInField
	for (const key of keys) {
		const shown = text ? `«${text}»` : ''
		const read = readAffixed(shown.slice(0, caret) + key + shown.slice(caret), caret + 1, text, '«', '»')
		text = read.text
		caret = 1 + read.caret
	}
	return text
}

describe('readAffixed', () => {
	it('keeps the affixes out of the text while typing', () => {
		expect(type('', 0, 'Hallo')).toBe('Hallo')
		expect(type('Hal', 4, 'lo')).toBe('Hallo')
		expect(type('Ho', 2, 'all')).toBe('Hallo')
	})

	it('takes typing outside the affixes into the text', () => {
		expect(type('Hal', 5, 'lo')).toBe('Hallo')
		expect(type('llo', 0, 'Ha')).toBe('Hallo')
	})

	it('allows the same characters in the text', () => {
		expect(type('a', 2, '»b')).toBe('a»b')
		expect(type('a', 1, '«b')).toBe('«ba')
	})

	it('ignores deleted affixes, reads a replaced text', () => {
		expect(readAffixed('«Hallo', 6, 'Hallo', '«', '»')).toEqual({ text: 'Hallo', caret: 5 })
		expect(readAffixed('Hallo»', 0, 'Hallo', '«', '»')).toEqual({ text: 'Hallo', caret: 0 })
		expect(readAffixed('x', 1, 'Hallo', '«', '»')).toEqual({ text: 'x', caret: 1 })
		expect(readAffixed('«»', 1, 'a', '«', '»')).toEqual({ text: '', caret: 0 })
	})

	it('leaves a field without affixes alone', () => {
		expect(readAffixed('Hallo', 3, 'Halo', '', '')).toEqual({ text: 'Hallo', caret: 3 })
		expect(readAffixed('Hallo', 5, 'Hall', '', '')).toEqual({ text: 'Hallo', caret: 5 })
	})
})
