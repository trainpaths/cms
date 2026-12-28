import { describe, expect, it } from 'vitest'
import { linkHost, webAddress } from './externalLink'

describe('webAddress', () => {
	it('takes complete web addresses only', () => {
		expect(webAddress(' https://example.com/a?b=1&c=2 ')).toBe('https://example.com/a?b=1&c=2')
		for (const wrong of [
			'',
			'example.com',
			'/about',
			'//x.ch',
			'javascript:alert(1)',
			'https://',
			'https://u:p@x.ch/',
		])
			expect(webAddress(wrong)).toBeNull()
	})
})

it('linkHost shows the website', () => {
	expect(linkHost('https://www.linkedin.com/posts/x')).toBe('linkedin.com')
})
