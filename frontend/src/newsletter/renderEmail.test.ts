import { describe, expect, it } from 'vitest'
import type { SiteConfig } from '../lib/web-editor/core/types'
import { emailLogo, type EmailState } from './email'
import { renderEmail } from './renderEmail'

const config: SiteConfig = {
	fields: { firmName: 'ACME & Sons' },
	groups: {
		contact: [
			{ id: 'p', key: 'phone', label: 'Phone', type: 'phone', value: '+49 1', address: null },
			{ id: 'e', key: 'email', label: 'Email', type: 'email', value: 'hi@acme.test', address: null },
		],
		socials: [
			{
				id: 'l',
				key: 'linkedin',
				label: 'LinkedIn',
				type: 'link',
				value: 'https://linkedin.com/acme',
				address: null,
			},
			{ id: 'i', key: 'instagram', label: 'Instagram', type: 'link', value: '', address: null },
		],
	},
	logo: { id: 'm', url: '/api/public/media/logo.png', alt: '', width: 800, height: 400 },
	icon: null,
	shareImage: null,
	updatedAt: null,
	footerLinks: [],
	newsletter: true,
}

const state = (overrides: Partial<EmailState> = {}): EmailState => ({
	kind: 'series',
	lang: 'en',
	baseUrl: 'https://site.test',
	config,
	subject: 'Tips <1>',
	body: {
		type: 'doc',
		content: [
			{ type: 'heading', attrs: { level: 3 }, content: [{ type: 'text', text: 'Hello <b>' }] },
			{ type: 'paragraph' },
			{
				type: 'paragraph',
				attrs: { textAlign: 'center' },
				content: [
					{ type: 'text', text: 'See ' },
					{ type: 'text', text: 'our ', marks: [{ type: 'link', attrs: { href: '/about' } }] },
					{
						type: 'text',
						text: 'page',
						marks: [{ type: 'link', attrs: { href: '/about' } }, { type: 'bold' }],
					},
					{ type: 'hardBreak' },
					{ type: 'text', text: 'here', marks: [{ type: 'link', attrs: { href: '#top' } }] },
				],
			},
			{ type: 'horizontalRule' },
		],
	},
	unsubscribeUrl: 'https://site.test/newsletter-unsubscribe?token=NEWSLETTER-TOKEN',
	...overrides,
})

describe('renderEmail', () => {
	it('is a whole document that needs nothing but inline styles', async () => {
		const { subject, html } = await renderEmail(state())
		expect(subject).toBe('Tips <1>')
		expect(html).toMatch(/^<!DOCTYPE html>\n<html lang="en-US">/)
		expect(html).toContain('<title>Tips &lt;1&gt;</title>')
		expect(html).toContain('Hello &lt;b&gt;')
		expect(html).toContain('ACME &amp; Sons')
		expect(html).not.toContain(' class=')
		// Vue's markers are gone, Outlook's comments are whole
		expect(html.match(/<!--.*?-->/gs)).toEqual([
			'<!--[if mso]><table role="presentation" width="600" cellpadding="0" cellspacing="0"><tr><td><![endif]-->',
			'<!--[if mso]></td></tr></table><![endif]-->',
		])
	})

	it('makes links absolute, one per link however it is formatted, none for anchors', async () => {
		const { html, text } = await renderEmail(state())
		expect(html.match(/href="https:\/\/site\.test\/about"/g)).toHaveLength(1)
		expect(html).not.toContain('#top')
		expect(html).toContain('src="https://site.test/api/public/media/logo.png"')
		expect(html).toContain('width="160" height="80"')
		expect(html).toContain('mailto:hi@acme.test')
		expect(html).toContain('https://linkedin.com/acme')
		expect(html).not.toContain('Instagram')
		expect(text).toContain('See our page (https://site.test/about)')
	})

	it('keeps the token placeholder in both parts', async () => {
		const { html, text } = await renderEmail(state())
		expect(html).toContain('href="https://site.test/newsletter-unsubscribe?token=NEWSLETTER-TOKEN"')
		expect(text).toContain('Unsubscribe: https://site.test/newsletter-unsubscribe?token=NEWSLETTER-TOKEN')
	})

	it('announces a post in the reader’s language', async () => {
		const { subject, html, text } = await renderEmail(
			state({
				kind: 'post',
				lang: 'de',
				subject: null,
				body: null,
				post: {
					title: 'Neues',
					slug: 'neues',
					description: 'Kurz gesagt',
					tags: [],
					publishedAt: null,
					hero: null,
				},
				actionUrl: 'https://site.test/de/neues',
			}),
		)
		expect(subject).toBe('Neuer Beitrag: Neues')
		expect(html).toContain('<html lang="de-CH">')
		expect(html).toContain('Kurz gesagt')
		expect(html).toContain('href="https://site.test/de/neues"')
		expect(text).toContain('Beitrag lesen: https://site.test/de/neues')
	})

	it('confirms a signup without an unsubscribe link', async () => {
		const { subject, html, text } = await renderEmail(
			state({
				kind: 'confirm',
				subject: null,
				body: null,
				unsubscribeUrl: null,
				actionUrl: 'https://site.test/newsletter-confirm?token=x',
			}),
		)
		expect(subject).toBe('Please confirm your subscription')
		expect(html).toContain('https://site.test/newsletter-confirm?token=x')
		expect(html + text).not.toContain('Unsubscribe')
	})

	it('shows the name when mail clients can’t show the logo', async () => {
		const webp = { ...config, logo: { ...config.logo!, url: '/api/public/media/logo.webp' } }
		expect(emailLogo({ config: webp, baseUrl: '' })).toBeNull()
		expect((await renderEmail(state({ config: webp }))).html).not.toContain('<img')
	})
})
