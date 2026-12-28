import { describe, expect, it } from 'vitest'
import { safeHref } from './links'

describe('safeHref', () => {
	it.each([
		'https://x.test/a?b=c:d',
		'HTTP://x.test',
		'mailto:a@x.test',
		'tel:+41',
		'/about',
		'/a:b',
		'#top',
		'about',
		'',
	])('keeps %s', (url) => expect(safeHref(url)).toBe(url))
	it.each([
		'javascript:alert(1)',
		' JavaScript:alert(1)',
		'java\nscript:alert(1)',
		'\u0001javascript:x',
		'data:text/html,x',
		'vbscript:x',
	])('refuses %j', (url) => expect(safeHref(url)).toBe('#'))
})
