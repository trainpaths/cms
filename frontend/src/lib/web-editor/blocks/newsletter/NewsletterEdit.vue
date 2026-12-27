<script setup lang="ts">
import type { BlockInstance } from '../../core/types'
import NewsletterForm from './NewsletterForm.vue'

/** The form as visitors see it, without function; its texts are in the block settings. */
defineProps<{ block: BlockInstance }>()
</script>

<template>
	<div inert>
		<NewsletterForm :block="block" />
	</div>
</template>
