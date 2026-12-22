<script setup lang="ts">
import type { TemplateProps } from '@trainpaths/cms/site'

/**
 * Template-only page example (cms.config.json: "template": "changelog", "editable": false): renders everything itself,
 * so the admin doesn't list the page.
 */
defineProps<TemplateProps>()
</script>

<template>
	<article
		class="mx-auto w-full max-w-3xl px-16 py-24"
		data-testid="changelog"
	>
		<h1 class="mt-0 text-3xl">{{ page.title }}</h1>
		<p class="mb-0">This page comes from the site's code.</p>
	</article>
</template>
