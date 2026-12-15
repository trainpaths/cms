<script setup lang="ts">
// Override example: footer variants (cms.config.json `footers`). `minimal` is a one-line footer with the text set in
// Configuration (or the page's override); everything else is the package's footer.
import Base from '@trainpaths/cms/src/components/SiteFooter.vue'
import type { ResolvedFooter, SiteConfig } from '@trainpaths/cms/site'

defineProps<{ config: SiteConfig | null; footer?: ResolvedFooter }>()
</script>

<template>
	<footer
		v-if="footer?.variant === 'minimal'"
		class="border-t border-gray-200 px-16 py-24 text-center font-sans text-sm text-gray-500"
		data-testid="playground-footer-minimal"
	>
		{{ footer.values.text || config?.fields.firmName }}
	</footer>
	<Base
		v-else
		:config="config"
		:footer="footer"
	/>
</template>
