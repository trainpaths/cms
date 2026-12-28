import { useI18n } from 'vue-i18n'
import { mergeMessages, type CmsI18n, type Messages } from '../i18n'

/**
 * `locales/newsletter/<code>.json`: texts of the signup form, the link pages and the emails. Apart from the public ones, which
 * every visitor downloads: import this only from code that loads where the newsletter is shown.
 */
const files = import.meta.glob<Messages>('../locales/newsletter/*.json', { eager: true, import: 'default' })

export const newsletterMessages = (code: string): Messages | undefined => files[`../locales/newsletter/${code}.json`]

const done = new WeakSet<object>()

/** Adds them to `i18n` once; what is there already (the instance's wording) wins. */
export function addNewsletterMessages(
	i18n: Pick<CmsI18n['global'], 'availableLocales' | 'getLocaleMessage' | 'setLocaleMessage'>,
) {
	if (done.has(i18n)) return
	done.add(i18n)
	for (const code of i18n.availableLocales)
		i18n.setLocaleMessage(
			code,
			mergeMessages(mergeMessages({}, newsletterMessages(code)), i18n.getLocaleMessage(code) as Messages),
		)
}

/** For components that show `newsletter.*` texts; call it in `setup`. */
export const useNewsletterMessages = () =>
	addNewsletterMessages(useI18n({ useScope: 'global' }) as unknown as CmsI18n['global'])
