import { createSSRApp, h } from 'vue'
import { createPinia } from 'pinia'
import { renderToString } from 'vue/server-renderer'
import { createCmsI18n, languageOf } from '../i18n'
import type { RichTextNode } from '../lib/web-editor/core/types'
import { useSiteConfigStore } from '../stores/siteConfig'
import NewsletterEmail from '../components/NewsletterEmail.vue'
import { addNewsletterMessages } from './messages'
import { emailText, type EmailState, type NewsletterEmailContent, type RenderedEmail } from './email'

const escapeHtml = (text: string) => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
const node = (type: 'paragraph' | 'heading', text: string): RichTextNode => ({
	type,
	...(type === 'heading' && { attrs: { level: 2 } }),
	content: [{ type: 'text', text }],
})
const doc = (...content: RichTextNode[]): RichTextNode => ({ type: 'doc', content })

/**
 * One newsletter email in `state.lang` (renderer, `POST /email`): the instance's or the built-in `NewsletterEmail.vue`. The
 * same for every recipient of the language: the API fills in the token of the links.
 */
export async function renderEmail(state: EmailState): Promise<RenderedEmail> {
	const language = languageOf(state.lang)
	const i18n = createCmsI18n(language)
	addNewsletterMessages(i18n.global)
	const { t } = i18n.global
	const { kind, post = null, actionUrl } = state

	const [subject, body, label] =
		kind === 'confirm'
			? [
					t('newsletter.email.confirmSubject'),
					doc(node('paragraph', t('newsletter.email.confirmText'))),
					t('newsletter.email.confirmButton'),
				]
			: kind === 'post' && post
				? [
						t('newsletter.email.newPost', { title: post.title }),
						doc(
							node('heading', post.title),
							...(post.description ? [node('paragraph', post.description)] : []),
						),
						t('newsletter.email.readPost'),
					]
				: [state.subject ?? '', state.body ?? null, '']
	const email: NewsletterEmailContent = {
		kind,
		lang: state.lang,
		subject,
		body,
		action: actionUrl ? { label, url: actionUrl } : null,
		post,
		unsubscribeUrl: state.unsubscribeUrl ?? null,
		baseUrl: state.baseUrl,
		config: state.config,
	}

	const app = createSSRApp({ render: () => h(NewsletterEmail, { email }) })
	const pinia = createPinia()
	app.use(pinia).use(i18n)
	useSiteConfigStore(pinia).set(state.config)
	// Vue's hydration markers mean nothing in a mail; Outlook's conditional comments stay
	const content = (await renderToString(app)).replace(/<!--(\[|\]|)-->/g, '')
	return {
		subject,
		html: `<!DOCTYPE html>
<html lang="${language.tag}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>${escapeHtml(subject)}</title></head>
<body style="margin:0;padding:0">${content}</body></html>`,
		text: emailText(email, {
			website: t('newsletter.email.website'),
			unsubscribe: t('newsletter.email.unsubscribe'),
		}),
	}
}
