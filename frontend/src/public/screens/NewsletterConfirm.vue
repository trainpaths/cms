<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { Alert, Button, Card } from '@trainpaths/nb-ui'
import { useNewsletterMessages } from '../../newsletter/messages'
import { postApiPublicNewsletterConfirm } from '../../api/sdk.gen'

/** The link of the confirm email (`newsletter.confirmSignup`). */
useNewsletterMessages()
const route = useRoute()
const status = ref<'pending' | 'done' | 'invalid' | 'failed'>('pending')

async function confirm() {
	const token = String(route.query.token ?? '')
	if (!token) {
		status.value = 'invalid'
		return
	}
	status.value = 'pending'
	try {
		status.value = (await postApiPublicNewsletterConfirm({ body: { token } })).data.found ? 'done' : 'invalid'
	} catch {
		// offline, server down: the link itself is fine
		status.value = 'failed'
	}
}
onMounted(confirm)
</script>

<template>
	<div class="mx-auto max-w-480 p-32 font-sans">
		<Card>
			<h1 class="mb-24 text-2xl font-bold">{{ $t('screens.newsletterConfirm.title') }}</h1>
			<Alert
				:type="status === 'done' ? 'success' : status === 'pending' ? 'info' : 'error'"
				data-testid="newsletter-confirm"
			>
				{{ $t(status === 'failed' ? 'newsletter.form.failed' : `newsletter.confirm.${status}`) }}
			</Alert>
			<Button
				v-if="status === 'failed'"
				class="mt-16"
				data-testid="newsletter-confirm-retry"
				@click="confirm"
			>
				{{ $t('newsletter.confirm.retry') }}
			</Button>
		</Card>
	</div>
</template>
