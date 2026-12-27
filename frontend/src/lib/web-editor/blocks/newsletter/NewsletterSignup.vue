<script setup lang="ts">
import type { BlockInstance } from '../../core/types'
import { useNewsletterSignup } from '../../../../newsletter/useNewsletterSignup'
import NewsletterForm from './NewsletterForm.vue'

/** The working signup form (public site). */
defineProps<{ block: BlockInstance }>()

const { email, website, status, error, confirmationNeeded, submit } = useNewsletterSignup()
</script>

<template>
	<NewsletterForm
		v-model:email="email"
		v-model:website="website"
		:block="block"
		:status="status"
		:error="error"
		:confirmation-needed="confirmationNeeded"
		@submit="submit"
	/>
</template>
