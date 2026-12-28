import { describe, expect, it } from 'vitest'
import templateSource from '../../server/template.js?raw'
import { render } from './entry-server'
import { description } from './head'
import type { PublicState } from './state'
import { splice } from '../../server/template'
import { setHtmlLang, siteLang, siteLanguages, titleSeparator } from '../../server/site-lang'
import { injectThemeStyle, themeColors, themeStyle } from '../../server/theme'
import { SCREEN_SLUGS } from '../../server/screens'
import { SCREENS } from './screens'
import { createPublicRouter } from './router'
import { usePublicPageStore } from './store'
import { createPinia } from 'pinia'
import { createMemoryHistory } from 'vue-router'
import type { BlockInstance, RichTextNode } from '../lib/web-editor'
import { localeBase, localeHref, localePath, stripLocale } from './locale'
import { safeRedirect } from './redirect'

const block = (
	name: string,
	attributes: Record<string, unknown>,
	innerBlocks: BlockInstance[] = [],
): BlockInstance => ({
	id: `${name}-${Math.random()}`,
	name,
	attributes,
	innerBlocks,
})

const state = (overrides: Partial<PublicState> = {}): PublicState => ({
	slug: 'about',
	baseUrl: 'https://site.test',
	lang: 'en',
	page: {
		title: 'About <us> $&',
		slug: 'about',
		publishedAt: null,
		template: null,
		metaTitle: '',
		metaDescription: '',
		kind: 'page',
		fields: {},
		tags: [],
		media: [{ id: 'm1', url: '/api/public/media/m1.png', alt: 'Team' }],
		blocks: [
			block('heading', { text: 'Hello', level: 2 }),
			block('paragraph', { text: 'We build things. </script><script>alert(1)</script>' }),
			block('card', { title: 'Card', mediaId: 'm1' }, [block('link', { label: 'Go', url: 'https://x.test' })]),
			block('link', { label: 'Bad', url: 'javascript:alert(1)' }),
		],
	},
	menu: { handle: 'main', items: [{ label: 'Contact', slug: 'contact', url: null, children: [] }] },
	config: {
		fields: { firmName: 'ACME' },
		groups: {
			contact: [
				{
					id: 'a',
					key: 'address',
					label: 'Address',
					type: 'address',
					value: '',
					address: { street: 'Main St 1', postalCode: '12345', city: 'Town', country: '' },
				},
				{ id: 'p', key: 'phone', label: 'Phone', type: 'phone', value: '+49 1', address: null },
				{ id: 'e', key: 'email', label: 'Email', type: 'email', value: '', address: null },
			],
			socials: [
				{
					id: 'i',
					key: 'instagram',
					label: 'Acme on Insta',
					type: 'link',
					value: 'https://instagram.com/acme',
					address: null,
					title: 'Acme on Insta',
				},
				{ id: 'l', key: 'linkedin', label: 'LinkedIn', type: 'link', value: '', address: null },
			],
		},
		logo: null,
		icon: null,
		shareImage: null,
		updatedAt: null,
		footerLinks: [{ title: 'Legal', slug: 'legal' }],
		newsletter: false,
	},
	posts: [],
	...overrides,
})

describe('render', () => {
	it('renders blocks, nav and footer to HTML', async () => {
		const { html } = await render(state())
		expect(html).toContain('Hello')
		expect(html).toContain('We build things.')
		expect(html).toContain('Bad')
		expect(html).not.toContain('href="javascript:')
		expect(html).toContain('href="/contact"')
		expect(html).toContain('href="/legal"')
		// footer: firm name + filled contact entries (empty email left out)
		expect(html).toContain('ACME')
		expect(html).toContain('12345 Town')
		expect(html).toContain('href="tel:+491"')
		expect(html).not.toContain('Email')
		// socials: filled ones only, icon + the owner's title, new tab
		expect(html).toContain('href="https://instagram.com/acme"')
		expect(html).toContain('data-icon="instagram"')
		expect(html).toContain('Acme on Insta')
		expect(html).not.toContain('LinkedIn')
		expect(html).toContain('src="/api/public/media/m1.png"')
		// staff admin bar is client-only
		expect(html).not.toContain('admin-bar')
	})

	it('renders the newsletter signup on the server, only while the newsletter is on', async () => {
		const base = state()
		const page = { ...base.page!, blocks: [block('newsletter', { title: 'Weekly tips' })] }
		const on = await render(state({ page, config: { ...base.config!, newsletter: true } }))
		expect(on.html).toContain('Weekly tips')
		expect(on.html).toContain('data-testid="newsletter-submit"')
		expect((await render(state({ page }))).html).not.toContain('Weekly tips')
	})

	it('builds head tags with escaped values and absolute URLs', async () => {
		const page = { ...state().page!, metaTitle: 'About <us> $&' }
		const { head } = await render(state({ page }))
		expect(head).toContain('<title>About &lt;us&gt; $&amp; | ACME</title>')
		expect(head).toContain('<meta property="og:title" content="About &lt;us&gt; $&amp;">')
		expect(head).toContain('<meta property="og:site_name" content="ACME">')
		expect(head).toContain('<link rel="canonical" href="https://site.test/about">')
		expect(head).toContain('<meta property="og:image" content="https://site.test/api/public/media/m1.png">')
		expect(head).not.toContain('<script>')
	})

	it('prefers the meta description, falls back to the share image', async () => {
		const base = state()
		const page = { ...base.page!, metaDescription: 'Who we are.', blocks: [block('paragraph', { text: 'First.' })] }
		const config = { ...base.config!, shareImage: { id: 's', url: '/api/public/media/s.png', alt: '' } }
		const { head } = await render(state({ page, config }))
		expect(head).toContain('<meta name="description" content="Who we are.">')
		expect(head).toContain('<meta property="og:image" content="https://site.test/api/public/media/s.png">')
	})

	it('has one h1: the title without the firm name', async () => {
		const h1 = async (page: Partial<NonNullable<PublicState['page']>>) => {
			const { html } = await render(state({ page: { ...state().page!, ...page } }))
			return [...html.matchAll(/<h1[^>]*>(.*?)<\/h1>/gs)].map((match) => match[1]!.trim())
		}
		expect(await h1({ title: 'About', metaTitle: 'Our team | ACME' })).toEqual(['Our team'])
		expect(await h1({ title: 'About' })).toEqual(['About'])
		expect(await h1({ title: 'Home', slug: 'home' })).toEqual(['ACME'])
		expect(await h1({ title: 'A post', kind: 'post', metaTitle: 'Meta' })).toEqual(['A post'])
	})

	it('embeds state that cannot close its script tag', async () => {
		const { state: json } = await render(state())
		expect(json).not.toContain('</script>')
		expect(JSON.parse(json).page.blocks[1].attributes.text).toContain('</script>')
	})

	it('renders theme colour keys as site theme variables, legacy hex as is, drops anything else', async () => {
		const page = {
			...state().page!,
			blocks: [
				block('paragraph', { text: 'a', textColor: 'brand-dark', backgroundColor: '#ff0000' }),
				block('paragraph', { text: 'b', textColor: 'red;position:fixed' }),
			],
		}
		const { html } = await render(state({ page }))
		expect(html).toContain('background-color:#ff0000;color:var(--color-brand-dark);')
		expect(html).not.toContain('position:fixed')
	})

	it('renders Text blocks: documents, and old strings with their alignment', async () => {
		const doc = {
			type: 'doc',
			content: [
				{ type: 'heading', attrs: { level: 2 }, content: [{ type: 'text', text: 'Title' }] },
				{ type: 'paragraph', content: [{ type: 'text', text: 'bold', marks: [{ type: 'bold' }] }] },
			],
		}
		const page = {
			...state().page!,
			blocks: [
				block('paragraph', { text: doc, alignment: 'right', textColor: 'brand-dark' }),
				block('paragraph', { text: 'One\ntwo\n\nThree', alignment: 'center' }),
			],
		}
		const { html, head } = await render(state({ page }))
		expect(html).toContain('<div class="rich-text py-16 rich-text-inherit"')
		expect(html).toContain('<h2>Title</h2><p><strong>bold</strong></p>')
		expect(html).toContain('<p class="text-center">One<br>two</p><p class="text-center">Three</p>')
		expect(head).toContain('<meta name="description" content="bold">')
	})

	it('a Text block without text renders nothing', async () => {
		const empty = { type: 'doc', content: [{ type: 'paragraph' }] }
		const page = {
			...state().page!,
			blocks: [block('paragraph', { text: '' }), block('paragraph', { text: empty }), block('paragraph', {})],
		}
		expect((await render(state({ page }))).html).not.toContain('rich-text')
	})

	it('renders the not-found page as noindex', async () => {
		const { html, head } = await render(state({ slug: 'nope', page: null }))
		expect(html).toContain('Page not found')
		expect(head).toContain('noindex')
	})
})

describe('images', () => {
	const photo = {
		id: 'm1',
		url: '/api/public/media/m1.png',
		alt: 'Team',
		width: 2400,
		height: 1200,
		variantWidths: [320, 640, 960, 1280, 1920],
	}
	const logo = {
		id: 'l',
		url: '/api/public/media/l.png',
		alt: 'Logo',
		width: 463,
		height: 173,
		variantWidths: [320, 640],
	}
	const withImages = (blocks: BlockInstance[], media = [photo]) =>
		state({ page: { ...state().page!, blocks, media } })
	const imgs = (html: string) => html.match(/<img[^>]*>/g) ?? []

	it('image block: srcset, sizes by its width, pixel size, first one loads first', async () => {
		const { html } = await render(
			withImages([block('image', { mediaId: 'm1', width: 50 }), block('image', { mediaId: 'm1' })]),
		)
		const [first, second] = imgs(html)
		expect(first).toContain('/api/public/media/m1-320.webp 320w, /api/public/media/m1-640.webp 640w')
		expect(first).toContain('sizes="(min-width: 768px) 384px, 50vw"')
		expect(first).toContain('width="2400" height="1200"')
		expect(first).toContain('src="/api/public/media/m1.png"')
		expect(first).toContain('loading="eager" fetchpriority="high"')
		expect(second).toContain('loading="lazy"')
		expect(second).not.toContain('fetchpriority')
	})

	it('a first image further down the page waits like the others', async () => {
		const text = () => block('paragraph', { text: 'Text' })
		const { html } = await render(withImages([text(), text(), text(), block('image', { mediaId: 'm1' })]))
		expect(imgs(html)[0]).toContain('loading="lazy"')
	})

	it('card, post hero, post list and logos', async () => {
		const page = { ...state().page!, kind: 'post' as const, heroMediaId: 'm1', media: [photo] }
		const post = { title: 'P', slug: 'p', hero: photo, description: '', tags: [], publishedAt: null }
		page.blocks = [block('card', { mediaId: 'm1' }), block('posts', {})]
		const { html } = await render(state({ page, posts: [post], config: { ...state().config!, logo } }))
		const all = imgs(html)
		expect(all).toHaveLength(5) // header, hero, card, post list, footer
		for (const img of all)
			for (const attr of [/ srcset="[^"]+-320\.webp 320w/, / sizes="[^"]+"/, / width="\d+"/, / height="\d+"/])
				expect(img).toMatch(attr)
		expect(all[0]).toContain('width="107" height="40" sizes="107px"')
		expect(all[1]).toContain('fetchpriority="high"')
		expect(all.filter((img) => img.includes('fetchpriority'))).toHaveLength(1)
	})

	it('without resized versions: the original, as before', async () => {
		const { html, head } = await render(state())
		expect(imgs(html)[0]).toContain('src="/api/public/media/m1.png"')
		expect(imgs(html)[0]).not.toContain('srcset')
		expect(head).toContain('<meta property="og:image" content="https://site.test/api/public/media/m1.png">')
		expect(head).not.toContain('og:image:width')
	})

	it("og:image: a post's hero before the images in its text", async () => {
		const other = { ...photo, id: 'm2', url: '/api/public/media/m2.png' }
		const page = { ...state().page!, kind: 'post' as const, heroMediaId: 'm1', media: [other, photo] }
		for (const blocks of [[], [block('image', { mediaId: 'm2' })]]) {
			const { head } = await render(state({ page: { ...page, blocks } }))
			expect(head).toContain(
				'<meta property="og:image" content="https://site.test/api/public/media/m1-1280.webp">',
			)
			expect(head).toContain('summary_large_image')
		}
	})

	it('og:image: a resized version with its size', async () => {
		const { head } = await render(withImages([block('image', { mediaId: 'm1' })]))
		expect(head).toContain('<meta property="og:image" content="https://site.test/api/public/media/m1-1280.webp">')
		expect(head).toContain('<meta property="og:image:width" content="1280">')
		expect(head).toContain('<meta property="og:image:height" content="640">')
	})
})

describe('customer screens', () => {
	it('render inside the site layout, titled and noindex', async () => {
		const { html, head } = await render(state({ slug: 'login', page: null }))
		expect(html).toContain('<form')
		expect(html).toContain('placeholder="Password"')
		expect(html).toContain('href="/contact"') // header
		expect(html).toContain('ACME') // footer
		expect(head).toContain('<title>Log in | ACME</title>')
		expect(head).toContain('noindex')
	})

	it('render account pages as a shell without user data', async () => {
		const { html, head } = await render(state({ slug: 'user/profile', page: null }))
		expect(html).toContain('Profile')
		expect(html).not.toContain('Logout')
		expect(head).toContain('<title>Profile | ACME</title>')
	})

	it('render links without the redirect query (added after hydration)', async () => {
		const { html } = await render(state({ slug: 'login', page: null }))
		expect(html).toContain('href="/register"')
	})

	it('hydrate as not-found when the server sent the not-found page for a screen path (public auth off)', async () => {
		const pinia = createPinia()
		usePublicPageStore(pinia).set('not-found', null)
		const router = createPublicRouter(createMemoryHistory(), pinia, (key) => key)
		await router.push('/login?x=1')
		expect(router.currentRoute.value.name).toBe('external')
		expect(router.currentRoute.value.fullPath).toBe('/login?x=1')
	})

	it('hydrate as the screen the server rendered', async () => {
		const pinia = createPinia()
		usePublicPageStore(pinia).set('user/profile', null)
		const router = createPublicRouter(createMemoryHistory(), pinia, (key) => key)
		await router.push('/user/profile')
		expect(router.currentRoute.value.name).toBe('user-profile')
	})

	it('match the slugs dev SSR serves (and the API mirrors)', () => {
		expect(SCREENS.map((screen) => screen.slug)).toEqual(SCREEN_SLUGS)
	})
})

describe('description', () => {
	it('uses the first non-empty paragraph, cut at a word boundary', () => {
		const long = 'word '.repeat(60)
		const text = description([block('paragraph', { text: '  ' }), block('paragraph', { text: long })])
		expect(text.length).toBeLessThanOrEqual(160)
		expect(text.endsWith('word…')).toBe(true)
	})
})

describe('splice', () => {
	it('template.js imports nothing (renderer images copy only it + render-server.js)', () => {
		expect(templateSource).not.toMatch(/^\s*(import|export .* from)\b/m)
	})

	it('keeps $ patterns in content literally', () => {
		const out = splice('<!--app-head--><!--app-html--><!--app-state-->', {
			head: '$&',
			html: "$'",
			state: '$1',
			tag: 'en',
		})
		expect(out).toBe("$&$'$1")
	})
})

describe('site lang (build time)', () => {
	it('reads site.lang, defaulting to en; comments and trailing commas are fine, strings stay untouched', () => {
		expect(siteLang('{}')).toBe('en')
		const json = `{
			// instance config
			"site": { "lang": "de-AT", },
			/* pages */ "pages": [{ "title": "a, ] // b", },],
		}`
		expect(siteLang(json)).toBe('de-AT')
	})

	it('rejects a value that is not a language tag', () => {
		expect(() => siteLang('{ "site": { "lang": "German" } }')).toThrow(/site.lang 'German'/)
	})

	it('reads the localized form: default first, then the localization', () => {
		const json = '{ "site": { "lang": { "default": "en-US", "localization": ["de-CH", "fr-CH"] } } }'
		expect(siteLanguages(json)).toEqual(['en-US', 'de-CH', 'fr-CH'])
		expect(siteLang(json)).toBe('en-US')
		expect(siteLanguages('{ "site": { "lang": "de-CH" } }')).toEqual(['de-CH'])
		expect(siteLanguages('{ "site": { "lang": { "localization": ["de"] } } }')).toEqual(['en', 'de'])
	})

	it('rejects a second language with the same code, unknown keys and bad tags', () => {
		const lang = (value: string) => `{ "site": { "lang": ${value} } }`
		expect(() => siteLanguages(lang('{ "default": "en-US", "localization": ["en-GB"] }'))).toThrow(/code 'en'/)
		expect(() => siteLanguages(lang('{ "default": "en", "languages": ["de"] }'))).toThrow(/unknown key 'languages'/)
		expect(() => siteLanguages(lang('{ "default": "en", "localization": ["Deutsch"] }'))).toThrow(/'Deutsch'/)
		expect(() => siteLanguages(lang('{ "default": "en", "localization": "de" }'))).toThrow(/list/)
		expect(() => siteLanguages(lang('5'))).toThrow(/language tag or/)
	})

	it('reads the title separator, | by default', () => {
		expect(titleSeparator('{}')).toBe('|')
		expect(titleSeparator('{ "site": { "titleSeparator": "-" } }')).toBe('-')
		for (const bad of ['" - "', '""', '"----"', '5'])
			expect(() => titleSeparator(`{ "site": { "titleSeparator": ${bad} } }`)).toThrow(/titleSeparator/)
	})

	it('replaces the template lang in any quoting, keeps other attributes', () => {
		expect(setHtmlLang('<html lang="en" class="x"><body></body></html>', 'de')).toBe(
			'<html class="x" lang="de"><body></body></html>',
		)
		expect(setHtmlLang("<html lang='en'>", 'de')).toBe('<html lang="de">')
		expect(setHtmlLang('<html lang=en>', 'de')).toBe('<html lang="de">')
		expect(setHtmlLang('<html>', 'de')).toBe('<html lang="de">')
	})
})

describe('theme colours (build time)', () => {
	it('reads theme.colors, none by default', () => {
		expect(themeColors('{}')).toEqual({})
		expect(
			themeColors('{ "theme": { "colors": { "primary": "#111", "soft-bg": "oklch(0.97 0 0 / 80%)", }, }, }'),
		).toEqual({
			primary: '#111',
			'soft-bg': 'oklch(0.97 0 0 / 80%)',
		})
	})

	it('rejects bad keys and values that could escape the style tag', () => {
		expect(() => themeColors('{ "theme": { "colors": { "Brand": "#000" } } }')).toThrow(/kebab-case/)
		expect(() => themeColors('{ "theme": { "colors": { "brand": "red" } } }')).toThrow(/theme.colors.brand/)
		expect(() => themeColors('{ "theme": { "colors": { "brand": "#000}</style>" } } }')).toThrow(/not a colour/)
		expect(() => themeColors('{ "theme": { "colors": ["#000"] } }')).toThrow(/must be an object/)
	})

	it('injects the variables into <head>, nothing without colours', () => {
		const style = themeStyle({ primary: '#111', brand: '#0f766e' })
		expect(style).toBe(
			'<style data-cms-theme>:root .site-theme{--color-primary:#111;--color-brand:#0f766e}</style>',
		)
		expect(injectThemeStyle('<head><title>x</title></head>', style)).toBe(`<head><title>x</title>${style}</head>`)
		expect(injectThemeStyle('<head></head>', themeStyle({}))).toBe('<head></head>')
	})
})

describe('languages (localized site: en-US default + de-CH, it-CH, fr-CH)', () => {
	it('renders German strings, prefixed links and the German <html lang>', async () => {
		const rendered = await render(state({ lang: 'de', slug: 'login', page: null }))
		expect(rendered.tag).toBe('de-CH')
		expect(rendered.html).toContain('href="/de/register"')
		expect(rendered.html).toContain('href="/de/contact"') // menu link
		expect(rendered.html).toContain('href="/de/legal"') // footer link
		expect(rendered.html).toContain('Deutsch') // footer language switch
		expect(rendered.html).not.toContain('>Log in<')
		expect(splice('<html lang="en-US"><!--app-html--></html>', rendered)).toMatch(/^<html lang="de-CH">/)
	})

	it('canonical, hreflang for every language + x-default, og:locale', async () => {
		const { head } = await render(state({ lang: 'de' }))
		expect(head).toContain('<link rel="canonical" href="https://site.test/de/about">')
		expect(head).toContain('<link rel="alternate" hreflang="en-US" href="https://site.test/about">')
		expect(head).toContain('<link rel="alternate" hreflang="de-CH" href="https://site.test/de/about">')
		expect(head).toContain('<link rel="alternate" hreflang="fr-CH" href="https://site.test/fr/about">')
		expect(head).toContain('<link rel="alternate" hreflang="it-CH" href="https://site.test/it/about">')
		expect(head).toContain('<link rel="alternate" hreflang="x-default" href="https://site.test/about">')
		expect(head).toContain('<meta property="og:locale" content="de_CH">')
		expect(head).toContain('<meta property="og:locale:alternate" content="en_US">')
		expect(head).not.toContain('og:locale:alternate" content="de_CH"')
	})

	it('home: /de, the default unprefixed', async () => {
		const page = { ...state().page!, slug: 'home' }
		expect((await render(state({ slug: 'home', page, lang: 'fr' }))).head).toContain('href="https://site.test/fr"')
		expect((await render(state({ slug: 'home', page }))).head).toContain(
			'<link rel="canonical" href="https://site.test/">',
		)
	})

	it('router with a language base resolves names and paths with the prefix', () => {
		const router = createPublicRouter(createMemoryHistory(localeBase('de')), createPinia(), (k) => k)
		expect(router.resolve({ name: 'home' }).href).toBe('/de/')
		expect(router.resolve('/login').href).toBe('/de/login')
		expect(router.resolve({ name: 'public-page', params: { slug: 'about' } }).href).toBe('/de/about')
	})

	it('localePath / stripLocale / localeBase', () => {
		expect(localePath('/about', 'de')).toBe('/de/about')
		expect(localePath('/', 'de')).toBe('/de')
		expect(localePath('/about', 'en')).toBe('/about')
		expect(localeBase('en')).toBe('/')
		expect(localeBase('fr')).toBe('/fr/')
		expect(stripLocale('/de/about')).toEqual({ code: 'de', path: '/about' })
		expect(stripLocale('/de')).toEqual({ code: 'de', path: '/' })
		expect(stripLocale('/de/')).toEqual({ code: 'de', path: '/' })
		expect(stripLocale('/de/user/profile')).toEqual({ code: 'de', path: '/user/profile' })
		expect(stripLocale('/about')).toEqual({ code: 'en', path: '/about' })
		expect(stripLocale('/en/about')).toEqual({ code: 'en', path: '/en/about' })
		expect(stripLocale('/es/about')).toEqual({ code: 'en', path: '/es/about' })
		expect(stripLocale('/')).toEqual({ code: 'en', path: '/' })
	})

	it('localeHref prefixes site paths only', () => {
		expect(localeHref('/about?x=1#y', 'de')).toBe('/de/about?x=1#y')
		expect(localeHref('/', 'fr')).toBe('/fr')
		expect(localeHref('/about', 'en')).toBe('/about')
		for (const url of [
			'https://x.test/a',
			'//x.test/a',
			'mailto:a@b.c',
			'#top',
			'/admin/pages',
			'/api/x',
			'/fr/about',
			'/en/about',
		])
			expect(localeHref(url, 'de')).toBe(url)
	})

	it('link blocks follow the page language', async () => {
		const page = { ...state().page!, blocks: [block('link', { label: 'Contact', url: '/contact' })] }
		expect((await render(state({ lang: 'de', page }))).html).toContain('href="/de/contact"')
		expect((await render(state({ page }))).html).toContain('href="/contact"')
	})

	it('safeRedirect strips a language prefix', () => {
		expect(safeRedirect('/de/about?x=1#y')).toBe('/about?x=1#y')
		expect(safeRedirect('/de')).toBe('/')
		expect(safeRedirect('/de/admin')).toBeNull()
		expect(safeRedirect('/fr/login')).toBeNull()
	})
})

describe('posts', () => {
	const post = (slug: string, tags: string[], publishedAt = '2026-03-01T12:00:00Z') => ({
		title: `Post ${slug}`,
		slug,
		hero: { id: `h-${slug}`, url: `/api/public/media/h-${slug}.png`, alt: `Hero ${slug}` },
		description: `About ${slug}`,
		tags,
		publishedAt,
	})

	it('renders a post with the post layout: hero, title, date, tags, text', async () => {
		const page = {
			...state().page!,
			title: 'Our news',
			kind: 'post' as const,
			heroMediaId: 'm1',
			tags: ['news'],
			publishedAt: '2026-03-01T23:30:00Z',
		}
		const { html } = await render(state({ page }))
		expect(html).toContain('data-testid="post"')
		expect(html).toContain('data-testid="post-hero"')
		expect(html).toContain('src="/api/public/media/m1.png"')
		expect(html).toContain('Our news')
		// UTC date: the server and every visitor agree
		expect(html).toContain('March 1, 2026')
		expect(html).toContain('>news</li>')
		expect(html).toContain('We build things.')
		expect(html).toContain('Bad')
		expect(html).not.toContain('href="javascript:')
	})

	const richText: RichTextNode = {
		type: 'doc',
		content: [
			{ type: 'heading', attrs: { level: 2, textAlign: 'center' }, content: [{ type: 'text', text: 'One' }] },
			{ type: 'heading', attrs: { level: 3 }, content: [{ type: 'text', text: 'Two' }] },
			{ type: 'heading', attrs: { level: 4 }, content: [{ type: 'text', text: 'Three' }] },
			{
				type: 'paragraph',
				attrs: { textAlign: 'right' },
				content: [
					{ type: 'text', text: 'Read <b> ' },
					{ type: 'text', text: 'all', marks: [{ type: 'bold' }, { type: 'italic' }, { type: 'underline' }] },
					{ type: 'hardBreak' },
					{ type: 'text', text: 'about ', marks: [{ type: 'link', attrs: { href: '/about' } }] },
					{
						type: 'text',
						text: 'us',
						marks: [{ type: 'link', attrs: { href: '/about' } }, { type: 'bold' }],
					},
				],
			},
			{ type: 'horizontalRule' },
			{
				type: 'paragraph',
				content: [
					{ type: 'text', text: 'Out', marks: [{ type: 'link', attrs: { href: 'https://x.test/a' } }] },
					{ type: 'text', text: 'Mail', marks: [{ type: 'link', attrs: { href: 'mailto:a@x.test' } }] },
				],
			},
		],
	}
	const richPost = (doc: RichTextNode) => ({
		...state().page!,
		kind: 'post' as const,
		blocks: [block('paragraph', { text: doc }), ...state().page!.blocks],
	})

	it('renders every node and mark of a rich text', async () => {
		const { html, head } = await render(state({ page: richPost(richText) }))
		expect(html).toContain('<h2 class="text-center">One</h2><h3>Two</h3><h4>Three</h4>')
		expect(html).toContain('<p class="text-right">Read &lt;b&gt; <strong><em><u>all</u></em></strong><br>')
		// one link around differently formatted words
		expect(html).toContain('<a href="/about">about <strong>us</strong></a></p><hr>')
		expect(html).toContain('<a href="https://x.test/a" target="_blank" rel="noopener noreferrer">Out</a>')
		expect(html).toContain('<a href="mailto:a@x.test">Mail</a>')
		expect(head).toContain('<meta name="description" content="Read &lt;b&gt; all about us">')
	})

	it('rich text links to site paths follow the page language', async () => {
		const { html } = await render(state({ page: richPost(richText), lang: 'de' }))
		expect(html).toContain('<a href="/de/about">about')
		expect(html).toContain('<a href="https://x.test/a"')
	})

	it('renders nothing for unknown nodes', async () => {
		const unknown = { type: 'image', text: 'secret' } as unknown as RichTextNode
		const { html } = await render(state({ page: richPost({ type: 'doc', content: [unknown] }) }))
		expect(html).not.toContain('<image')
	})

	it('posts block lists the published posts filtered by tags and limit', async () => {
		const page = {
			...state().page!,
			blocks: [block('posts', { tags: 'News, events', limit: 2 })],
		}
		const posts = [post('a', ['news']), post('b', ['other']), post('c', ['events']), post('d', ['news'])]
		const { html } = await render(state({ page, posts }))
		expect(html).toContain('href="/a"')
		expect(html).toContain('href="/c"')
		expect(html).not.toContain('href="/b"')
		// limit 2
		expect(html).not.toContain('href="/d"')
		expect(html).toContain('Hero a')
		expect(html).toContain('About c')
	})

	it('embeds the posts only in pages that show some', async () => {
		const posts = [post('a', ['news'])]
		const embedded = async (blocks: BlockInstance[]) =>
			JSON.parse((await render(state({ page: { ...state().page!, blocks }, posts }))).state).posts
		expect(await embedded([block('paragraph', { text: 'Hi' })])).toBeNull()
		expect(await embedded([block('posts', {})])).toEqual(posts)
		// also when none match: the visitor's browser renders the same empty list
		expect(await embedded([block('posts', { tags: 'other' })])).toEqual(posts)
	})
})
