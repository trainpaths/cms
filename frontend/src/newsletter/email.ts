import type { ConfigEntry, MediaRef, PublicPostSummary, RichTextNode, SiteConfig } from '../lib/web-editor/core/types'
import { entryHref, filledEntries, firmName } from '../lib/siteConfig'
import { localeHref } from '../public/locale'

/** What the API sends to the renderer's `POST /email`; mirrors `EmailState` in `RendererClient.cs`. */
export interface EmailState {
	/** `series`: subject + body of the owner; `post`: a new post; `confirm`: the signup's link. */
	kind: 'series' | 'post' | 'confirm'
	lang: string
	/** Site origin, no trailing slash: mails need absolute addresses. */
	baseUrl: string
	config: SiteConfig
	subject?: string | null
	body?: RichTextNode | null
	post?: PublicPostSummary | null
	actionUrl?: string | null
	unsubscribeUrl?: string | null
}

export interface RenderedEmail {
	subject: string
	html: string
	text: string
}

/** What `NewsletterEmail.vue` shows, whatever the kind. */
export interface NewsletterEmailContent {
	kind: EmailState['kind']
	lang: string
	subject: string
	body: RichTextNode | null
	/** Button under the text. */
	action: { label: string; url: string } | null
	/** The announced post, for designs that show its image. */
	post: PublicPostSummary | null
	/** null = no link (confirm email). */
	unsubscribeUrl: string | null
	/** '' in the admin's preview: images from this origin. */
	baseUrl: string
	config: SiteConfig | null
}

/** Inline styles of the text per element: mail clients ignore stylesheets. The admin's editor shows the same. */
export const emailTextStyles = {
	p: 'margin:0 0 16px',
	h2: 'margin:24px 0 12px;font-size:24px;line-height:1.3;font-weight:bold',
	h3: 'margin:24px 0 12px;font-size:20px;line-height:1.3;font-weight:bold',
	h4: 'margin:24px 0 12px;font-size:17px;line-height:1.3;font-weight:bold',
	hr: 'margin:24px 0;border:0;border-top:1px solid #e0e0e0',
	a: 'color:#0066cc;text-decoration:underline',
}

/** An owner's link target as it works in a mail: absolute, in the mail's language; '' = leads nowhere there (#anchor). */
export const emailHref = (href: string, baseUrl: string, lang: string) =>
	href.startsWith('#') ? '' : href.startsWith('/') ? baseUrl + localeHref(href, lang) : href

/** The site itself, then the owner's email addresses and socials (Configuration). */
export function emailLinks(
	{ config, baseUrl, lang }: Pick<NewsletterEmailContent, 'config' | 'baseUrl' | 'lang'>,
	websiteLabel: string,
): { key: string; label: string; url: string }[] {
	const link = (entry: ConfigEntry) => ({ key: entry.key, label: entry.label, url: entryHref(entry)! })
	return [
		{ key: 'website', label: websiteLabel, url: emailHref('/', baseUrl, lang) },
		...filledEntries(config, 'contact')
			.filter((entry) => entry.type === 'email')
			.map(link),
		...filledEntries(config, 'socials')
			.filter((entry) => entry.type === 'link')
			.map(link),
	]
}

/** The site's logo fitted into `box` (px), null when there is none a mail client shows (Outlook: no WebP, no SVG). */
export function emailLogo(
	{ config, baseUrl }: Pick<NewsletterEmailContent, 'config' | 'baseUrl'>,
	[maxWidth, maxHeight]: [number, number] = [200, 80],
): { url: string; width: number; height: number } | null {
	const logo: MediaRef | null = config?.logo ?? null
	if (!logo?.width || !logo.height || !/\.(png|jpe?g|gif)$/i.test(logo.url)) return null
	const scale = Math.min(1, maxWidth / logo.width, maxHeight / logo.height)
	return { url: baseUrl + logo.url, width: Math.round(logo.width * scale), height: Math.round(logo.height * scale) }
}

export const emailCopyright = (config: SiteConfig | null) =>
	[`© ${new Date().getFullYear()}`, firmName(config)].filter(Boolean).join(' ')

/** Neighbouring runs with the same link as one group: one link for words formatted differently. */
export function linkRuns(node: RichTextNode): { href?: string; nodes: RichTextNode[] }[] {
	const groups: { href?: string; nodes: RichTextNode[] }[] = []
	for (const child of node.content ?? []) {
		const href = child.marks?.find((mark) => mark.type === 'link')?.attrs?.href
		const last = groups.at(-1)
		if (last && last.href === href) last.nodes.push(child)
		else groups.push({ href, nodes: [child] })
	}
	return groups
}

function blockText(node: RichTextNode, { baseUrl, lang }: NewsletterEmailContent): string {
	if (node.type === 'horizontalRule') return '---'
	return linkRuns(node)
		.map(({ href, nodes }) => {
			const text = nodes.map((n) => (n.type === 'hardBreak' ? '\n' : (n.text ?? ''))).join('')
			const url = href ? emailHref(href, baseUrl, lang).replace(/^(mailto|tel):/i, '') : ''
			return !url || url === text ? text : `${text} (${url})`
		})
		.join('')
}

/** The mail's plain text part. */
export function emailText(email: NewsletterEmailContent, labels: { website: string; unsubscribe: string }): string {
	const { action, unsubscribeUrl } = email
	return [
		...(email.body?.content ?? []).map((node) => blockText(node, email)),
		...(action ? [`${action.label}: ${action.url}`] : []),
		[
			'--',
			...emailLinks(email, labels.website).map(({ label, url }) => `${label}: ${url.replace(/^mailto:/, '')}`),
			emailCopyright(email.config),
		].join('\n'),
		...(unsubscribeUrl ? [`${labels.unsubscribe}: ${unsubscribeUrl}`] : []),
	].join('\n\n')
}
