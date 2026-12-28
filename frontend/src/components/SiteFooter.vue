<script setup lang="ts">
import { computed } from 'vue'
import type { SiteConfig } from '../lib/web-editor'
import type { TemplatePage } from '../public/templates'
import { filledEntries, firmName as firmNameOf } from '../lib/siteConfig'
import MediaImage from './MediaImage.vue'
import SiteConfigEntry from './SiteConfigEntry.vue'
import SocialIcon from './SocialIcon.vue'
import { useConfigLabels } from '../i18n/siteConfigLabels'
import { IS_LOCALIZED } from '../i18n/languages'
import LanguageDropdown from './LanguageDropdown.vue'

/**
 * Public site footer (default; instances override it to place their own groups): the owner's logo, firm name and
 * filled contact entries (address as lines, mailto/tel/link by type), then the published footer pages (instance config
 * `"footer": true`), the filled socials (core group: icon + title) and, on a localized site, the language switch. Nothing is
 * rendered when all of these are empty.
 */
// `page`: the page shown (null on not-found / customer screens), for overrides that vary by page (`page.fields`)
const props = defineProps<{ config: SiteConfig | null; page?: TemplatePage | null }>()

const labels = useConfigLabels()
const firmName = computed(() => firmNameOf(props.config))
const contact = computed(() => filledEntries(props.config, 'contact'))
const logo = computed(() => props.config?.logo ?? null)
const links = computed(() => props.config?.footerLinks ?? [])
const socials = computed(() => filledEntries(props.config, 'socials'))
const hasContent = computed(() => !!logo.value || !!firmName.value || contact.value.length > 0)
const bottomRow = computed(() => links.value.length > 0 || socials.value.length > 0 || IS_LOCALIZED)
const visible = computed(() => hasContent.value || bottomRow.value)
</script>

<template>
	<footer
		v-if="visible"
		class="mt-auto border-t border-gray-200 bg-gray-50 font-sans"
		data-testid="site-footer"
	>
		<div
			v-if="hasContent"
			class="mx-auto flex max-w-5xl flex-col gap-24 px-24 py-32 md:flex-row md:gap-48"
		>
			<div class="flex flex-col gap-12 self-start">
				<MediaImage
					v-if="logo"
					:media="logo"
					:alt="logo.alt || $t('site.logo')"
					:fit="[200, 48]"
					class="max-h-48 max-w-200 object-contain"
					data-testid="site-footer-logo"
				/>
				<p
					v-if="firmName"
					class="m-0 text-sm font-semibold text-gray-900"
					data-testid="site-footer-firm"
				>
					{{ firmName }}
				</p>
			</div>
			<dl class="m-0 grid flex-1 grid-cols-1 gap-x-32 gap-y-16 sm:grid-cols-2 lg:grid-cols-3">
				<div
					v-for="entry in contact"
					:key="entry.id"
					class="min-w-0"
					data-testid="site-footer-entry"
				>
					<dt class="text-xs font-medium uppercase tracking-wide text-gray-500">
						{{ labels.entry('contact', entry.key, entry.label) }}
					</dt>
					<dd class="m-0 mt-2 text-sm text-gray-800">
						<SiteConfigEntry :entry="entry" />
					</dd>
				</div>
			</dl>
		</div>
		<div
			v-if="bottomRow"
			class="mx-auto flex max-w-5xl flex-wrap items-center gap-x-24 gap-y-8 px-24 py-16 text-xs"
			:class="{ 'border-t border-gray-200': hasContent }"
		>
			<nav
				v-if="links.length"
				class="flex flex-wrap gap-x-24 gap-y-8"
				:aria-label="$t('site.legalNav')"
			>
				<RouterLink
					v-for="link in links"
					:key="link.slug"
					:to="{ name: 'public-page', params: { slug: link.slug } }"
					class="text-gray-500 no-underline hover:text-gray-800 hover:underline"
					data-testid="site-footer-link"
				>
					{{ link.title }}
				</RouterLink>
			</nav>
			<nav
				v-if="socials.length"
				class="flex flex-wrap gap-x-16 gap-y-8"
				:aria-label="$t('site.socialNav')"
			>
				<a
					v-for="social in socials"
					:key="social.id"
					:href="social.value"
					target="_blank"
					rel="noopener noreferrer"
					class="inline-flex items-center gap-6 text-gray-500 no-underline hover:text-gray-800 hover:underline"
					data-testid="site-footer-social"
				>
					<SocialIcon :name="social.key" />
					{{ labels.entry('socials', social.key, social.label) }}
				</a>
			</nav>
			<LanguageDropdown
				v-if="IS_LOCALIZED"
				align="end"
				class="ml-auto"
			/>
		</div>
	</footer>
</template>
