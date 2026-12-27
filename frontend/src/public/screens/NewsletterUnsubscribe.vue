<script setup lang="ts">
import { ref } from 'vue'
import { useRoute } from 'vue-router'
import { Alert, Button, Card } from '@trainpaths/nb-ui'
import { useNewsletterMessages } from '../../newsletter/messages'
import { postApiPublicNewsletterUnsubscribe } from '../../api/sdk.gen'

/** The unsubscribe link of every newsletter email. Asks first: mail scanners open links too. */
useNewsletterMessages()
const route = useRoute()
const status = ref<'question' | 'done' | 'invalid'>('question')
const sending = ref(false)
const failed = ref(false)

async function unsubscribe() {
	sending.value = true
	failed.value = false
	try {
		const { data } = await postApiPublicNewsletterUnsubscribe({ query: { token: String(route.query.token ?? '') } })
		status.value = data.found ? 'done' : 'invalid'
	} catch {
		failed.value = true
	} finally {
		sending.value = false
	}
}
</script>

<template>
	<div class="mx-auto max-w-480 p-32 font-sans">
		<Card>
			<h1 class="mb-24 text-2xl font-bold">{{ $t('screens.newsletterUnsubscribe.title') }}</h1>
			<Alert
				v-if="status !== 'question'"
				:type="status === 'done' ? 'success' : 'info'"
				data-testid="newsletter-unsubscribed"
			>
				{{ $t(`newsletter.unsubscribe.${status}`) }}
			</Alert>
			<template v-else>
				<p class="mt-0 mb-16">{{ $t('newsletter.unsubscribe.question') }}</p>
				<Alert
					v-if="failed"
					type="error"
					class="mb-16"
				>
					{{ $t('newsletter.form.failed') }}
				</Alert>
				<Button
					:loading="sending"
					:disabled="sending"
					data-testid="newsletter-unsubscribe"
					@click="unsubscribe"
				>
					{{ $t('newsletter.unsubscribe.submit') }}
				</Button>
			</template>
		</Card>
	</div>
</template>
