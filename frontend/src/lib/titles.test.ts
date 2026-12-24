import { describe, expect, it } from 'vitest'
import { documentTitle, mainHeading, screenTitle, withoutFirm } from './titles'
import type { SiteConfig } from './web-editor/core/types'

const config = (firmName: string) => ({ fields: { firmName }, groups: {} }) as unknown as SiteConfig
const ACME = config('ACME')
const page = (title: string, metaTitle = '', slug = 'about') => ({ title, metaTitle, slug })
const home = (metaTitle = '') => page('Home', metaTitle, 'home')

describe('documentTitle', () => {
	it('is "meta title | firm name", without a meta title the page title', () => {
		expect(documentTitle(page('About', 'Our team'), ACME)).toBe('Our team | ACME')
		expect(documentTitle(page('About', '  '), ACME)).toBe('About | ACME')
	})

	it('home without a meta title: the firm name alone', () => {
		expect(documentTitle(home(), ACME)).toBe('ACME')
		expect(documentTitle(home('Welcome'), ACME)).toBe('Welcome | ACME')
		expect(documentTitle(home(), config(''))).toBe('Home')
	})

	it('without a firm name: the title alone', () => {
		expect(documentTitle(page('About', 'Our team'), config(''))).toBe('Our team')
		expect(documentTitle(page('About'), null)).toBe('About')
	})

	it('has the firm name once when the owner typed it too', () => {
		expect(documentTitle(page('About', 'Our team - ACME'), ACME)).toBe('Our team | ACME')
	})

	it('names the missing page and customer screens', () => {
		expect(documentTitle(null, ACME)).toBe('Page not found | ACME')
		expect(documentTitle(null, null)).toBe('Page not found')
		expect(screenTitle('Log in', ACME)).toBe('Log in | ACME')
		expect(screenTitle('Log in', null)).toBe('Log in')
	})
})

describe('withoutFirm', () => {
	it('takes the firm name and its separator off the end', () => {
		for (const title of ['Our team | ACME', 'Our team - ACME ', 'Our team – acme', 'Our team · ACME'])
			expect(withoutFirm(title, 'ACME')).toBe('Our team')
	})

	it('leaves other titles alone', () => {
		for (const title of ['ACME', '| ACME', 'Welcome to ACME', 'ACME | Our team', 'Our team', ''])
			expect(withoutFirm(title, 'ACME')).toBe(title)
		expect(withoutFirm('Our team | X', '')).toBe('Our team | X')
	})
})

describe('mainHeading', () => {
	it('is the title without the firm name; home without a meta title: the firm name', () => {
		expect(mainHeading(page('About', 'Our team | ACME'), ACME)).toBe('Our team')
		expect(mainHeading(page('About'), ACME)).toBe('About')
		expect(mainHeading(home(), ACME)).toBe('ACME')
		expect(mainHeading(home(), null)).toBe('Home')
	})
})
