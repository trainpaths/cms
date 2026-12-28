import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { postApiPublicNewsletterSubscribe } from '../api/sdk.gen'
import { useLanguageSwitch } from '../i18n'
import { useSiteConfigStore } from '../stores/siteConfig'
import { useNewsletterMessages } from './messages'

/**
 * Newsletter signup without a look: bind `email` and `website` (a field people don't see; bots fill it), call `submit`.
 * The built-in `newsletter` block uses it, a site's own form can too.
 */
export function useNewsletterSignup() {
	useNewsletterMessages()
	const { t } = useI18n()
	const language = useLanguageSwitch()
	const siteConfig = useSiteConfigStore()

	const email = ref('')
	const website = ref('')
	const status = ref<'idle' | 'sending' | 'done'>('idle')
	const confirmationNeeded = ref(false)
	const error = ref('')

	async function submit(): Promise<void> {
		if (status.value === 'sending') return
		error.value = ''
		if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.value.trim())) {
			error.value = t('newsletter.form.invalid')
			return
		}
		status.value = 'sending'
		try {
			const { data } = await postApiPublicNewsletterSubscribe({
				body: { email: email.value.trim(), lang: language?.current.value.code, website: website.value },
			})
			confirmationNeeded.value = data.confirmationNeeded
			status.value = 'done'
		} catch (e) {
			error.value = t(
				(e as { status?: number }).status === 400 ? 'newsletter.form.invalid' : 'newsletter.form.failed',
			)
			status.value = 'idle'
		}
	}

	return {
		/** The site has a newsletter (`newsletter.enabled`): else show nothing. */
		enabled: computed(() => !!siteConfig.config?.newsletter),
		email,
		website,
		status,
		error,
		/** After `done`: the link in a first email has to be opened. */
		confirmationNeeded,
		submit,
	}
}
