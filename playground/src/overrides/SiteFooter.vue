<script setup lang="ts">
// Override example: page fields (cms.config.json `pageFields`). The package footer, plus the page's `footerNote`; empty
// `footerNoteAlign` = centre, the config's `default`.
import Base from '@trainpaths/cms/src/components/SiteFooter.vue'
import type { SiteConfig, TemplatePage } from '@trainpaths/cms/site'

defineProps<{ config: SiteConfig | null; page?: TemplatePage | null }>()
</script>

<template>
	<Base
		:config="config"
		:page="page"
	/>
	<p
		v-if="page?.fields?.footerNote"
		class="m-0 px-16 pb-24 font-sans text-sm text-gray-500"
		:class="page.fields.footerNoteAlign === 'left' ? 'text-left' : 'text-center'"
		data-testid="playground-footer-note"
	>
		{{ page.fields.footerNote }}
	</p>
</template>
