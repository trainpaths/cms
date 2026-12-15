<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Select } from '@trainpaths/nb-ui'
import SettingsSection from './SettingsSection.vue'
import FooterFields from '../../../components/config/FooterFields.vue'
import { useConfigLabels } from '../../../i18n/siteConfigLabels'
import { useEditorStore } from '../../../stores/editor'
import { useInstanceStore } from '../../../stores/instance'
import { useSiteConfigStore } from '../../../stores/siteConfig'

/**
 * The page's footer (instance config `footer.variants`): its variant (`''` = the site's default for pages / posts, set in
 * Configuration) and overrides of that variant's site-wide content. Hidden when the instance has a single footer
 * without fields.
 */
const store = useEditorStore()
const { t } = useI18n()
const labels = useConfigLabels()
const siteConfig = useSiteConfigStore()
const footers = computed(() => useInstanceStore().config.footers)
const visible = computed(() => footers.value.length > 1 || footers.value.some((f) => f.fields.length > 0))

const label = (key: string) => {
	const footer = footers.value.find((f) => f.key === key)
	return footer ? labels.footer(footer.key, footer.label) : key
}
const siteDefault = computed(() => {
	const defaults = siteConfig.config?.footer
	return (store.pageKind === 'post' ? defaults?.posts : defaults?.pages) || footers.value[0]?.key || ''
})
const options = computed(() => [
	{ value: '', label: t('admin.footer.siteDefault', { name: label(siteDefault.value) }) },
	...footers.value.map((f) => ({ value: f.key, label: labels.footer(f.key, f.label) })),
])
// the footer the page shows: its own choice, else the site's default
const variant = computed(() => footers.value.find((f) => f.key === (store.pageFooter.variant || siteDefault.value)))

const choice = computed({
	get: () => store.pageFooter.variant,
	set: (value: string) => store.setFooter({ ...store.pageFooter, variant: value }),
})
const overrides = computed({
	get: () => (variant.value ? (store.pageFooter.values[variant.value.key] ?? {}) : {}),
	set: (values: Record<string, string>) => {
		if (!variant.value) return
		const filled = Object.fromEntries(Object.entries(values).filter(([, v]) => v.trim()))
		const { [variant.value.key]: _, ...others } = store.pageFooter.values
		store.setFooter({
			...store.pageFooter,
			values: Object.keys(filled).length ? { ...others, [variant.value.key]: filled } : others,
		})
	},
})
const inherited = computed(() => (variant.value ? (siteConfig.config?.footer.values[variant.value.key] ?? {}) : {}))
</script>

<template>
	<SettingsSection
		v-if="visible"
		:title="$t('admin.footer.title')"
	>
		<div
			class="flex flex-col gap-12"
			data-testid="page-footer-settings"
		>
			<!-- the section title names it -->
			<Select
				v-if="footers.length > 1"
				v-model="choice"
				:options="options"
				:aria-label="$t('admin.footer.variant')"
				data-testid="page-footer-variant"
			/>
			<template v-if="variant?.fields.length">
				<p class="m-0 text-xs text-gray-500">{{ $t('admin.footer.overrideHint') }}</p>
				<FooterFields
					v-model="overrides"
					:variant="variant"
					:inherited="inherited"
					test-id="page-footer"
					@error="store.errorMessage = $event"
				/>
			</template>
		</div>
	</SettingsSection>
</template>
