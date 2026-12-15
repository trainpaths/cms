import { describe, expect, it } from 'vitest'
import type { SiteConfig } from './web-editor/core/types'
import { resolveFooter } from './footer'

const siteImage = { id: 'a1', url: '/site.png', alt: 'Site' }
const pageImage = { id: 'b2', url: '/page.png', alt: 'Page' }

const config = {
	footer: {
		pages: 'rich',
		posts: 'slim',
		values: { rich: { text: 'Site text', image: 'a1', imageLeft: 'true' } },
		media: [siteImage],
	},
} as unknown as SiteConfig

describe('resolveFooter', () => {
	it('uses the default of the page kind and the site-wide values', () => {
		expect(resolveFooter({ kind: 'page' }, config)).toEqual({
			variant: 'rich',
			values: { text: 'Site text', image: 'a1', imageLeft: 'true' },
			media: { image: siteImage },
		})
		expect(resolveFooter({ kind: 'post' }, config).variant).toBe('slim')
		expect(resolveFooter(null, config).variant).toBe('rich')
	})

	it("lays the page's filled overrides of its variant on top", () => {
		const footer = resolveFooter(
			{
				kind: 'post',
				footer: { variant: 'rich', values: { rich: { image: 'b2', text: '' }, slim: { text: 'ignored' } } },
				media: [pageImage],
			},
			config,
		)
		expect(footer).toEqual({
			variant: 'rich',
			values: { text: 'Site text', image: 'b2', imageLeft: 'true' },
			media: { image: pageImage },
		})
	})

	it('falls back to the core footer without a site config', () => {
		expect(resolveFooter({ kind: 'page' }, null)).toEqual({ variant: 'default', values: {}, media: {} })
	})
})
