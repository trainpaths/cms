<script setup lang="ts">
import { computed, defineAsyncComponent } from 'vue'
import type { BlockInstance } from '../../core/types'
import { useSiteConfigStore } from '../../../../stores/siteConfig'

defineProps<{ block: BlockInstance }>()

// every block's view is in every visitor's download: the form only loads where the block is
const NewsletterSignup = defineAsyncComponent(() => import('./NewsletterSignup.vue'))

const siteConfig = useSiteConfigStore()
const enabled = computed(() => !!siteConfig.config?.newsletter)
</script>

<template>
	<NewsletterSignup
		v-if="enabled"
		:block="block"
	/>
</template>
