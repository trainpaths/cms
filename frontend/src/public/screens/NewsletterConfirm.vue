<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { Alert, Card } from '@trainpaths/nb-ui'
import { useNewsletterMessages } from '../../newsletter/messages'
import { postApiPublicNewsletterConfirm } from '../../api/sdk.gen'

/** The link of the confirm email (`newsletter.confirmSignup`). */
useNewsletterMessages()
const route = useRoute()
const status = ref<'pending' | 'done' | 'invalid'>('pending')

onMounted(async () => {
	const token = String(route.query.token ?? '')
	const found =
		!!token &&
		(await postApiPublicNewsletterConfirm({ body: { token } }).then(
			({ data }) => data.found,
			() => false,
		))
	status.value = found ? 'done' : 'invalid'
})
</script>

<template>
	<div class="mx-auto max-w-480 p-32 font-sans">
		<Card>
			<h1 class="mb-24 text-2xl font-bold">{{ $t('screens.newsletterConfirm.title') }}</h1>
			<Alert
				:type="status === 'done' ? 'success' : status === 'invalid' ? 'error' : 'info'"
				data-testid="newsletter-confirm"
			>
				{{ $t(`newsletter.confirm.${status}`) }}
			</Alert>
		</Card>
	</div>
</template>
