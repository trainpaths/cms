<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Checkbox, FormField, Input, Select } from '@trainpaths/nb-ui'
import { CONFIG_VALUE_MAX, MediaActions, type FooterVariantDef } from '../../lib/web-editor'
import { useConfigLabels } from '../../i18n/siteConfigLabels'
import { useMediaStore } from '../../stores/media'

/**
 * The fields of one footer variant (instance config `footer.variants`): text, image (media id), checkbox (`'true'`/`'false'`).
 * Site-wide values in Configuration; with `inherited` (the site-wide values) a page's overrides, where empty = the
 * site value (shown as placeholder / preview).
 */
const props = defineProps<{ variant: FooterVariantDef; inherited?: Record<string, string>; testId: string }>()
const values = defineModel<Record<string, string>>({ required: true })
const emit = defineEmits<{ error: [message: string] }>()

const { t } = useI18n()
const labels = useConfigLabels()
const media = useMediaStore()
const overriding = computed(() => props.inherited !== undefined)

const get = (key: string) => values.value[key] ?? ''
function set(key: string, value: string) {
	values.value = { ...values.value, [key]: value }
}
const imageOf = (key: string) => {
	const id = get(key) || props.inherited?.[key] || ''
	return id ? media.get(id) : null
}
const yesNo = (value: string | undefined) => (value === 'true' ? t('admin.footer.yes') : t('admin.footer.no'))
const checkboxOptions = (key: string) => [
	{ value: '', label: t('admin.footer.siteValue', { value: yesNo(props.inherited?.[key]) }) },
	{ value: 'true', label: t('admin.footer.yes') },
	{ value: 'false', label: t('admin.footer.no') },
]
</script>

<template>
	<div class="flex flex-col gap-12">
		<template
			v-for="field in variant.fields"
			:key="field.key"
		>
			<FormField
				v-if="field.type === 'text'"
				:label="labels.footerField(variant.key, field.key, field.label)"
			>
				<Input
					:model-value="get(field.key)"
					:maxlength="CONFIG_VALUE_MAX"
					:placeholder="overriding ? inherited?.[field.key] || t('admin.footer.empty') : ''"
					:data-testid="`${testId}-${field.key}`"
					@update:model-value="set(field.key, String($event ?? ''))"
				/>
			</FormField>
			<Checkbox
				v-else-if="field.type === 'checkbox' && !overriding"
				:model-value="get(field.key) === 'true'"
				:label="labels.footerField(variant.key, field.key, field.label)"
				:data-testid="`${testId}-${field.key}`"
				@update:model-value="set(field.key, $event ? 'true' : 'false')"
			/>
			<FormField
				v-else-if="field.type === 'checkbox'"
				:label="labels.footerField(variant.key, field.key, field.label)"
			>
				<Select
					:model-value="get(field.key)"
					:options="checkboxOptions(field.key)"
					:data-testid="`${testId}-${field.key}`"
					@update:model-value="set(field.key, String($event ?? ''))"
				/>
			</FormField>
			<div
				v-else
				class="flex flex-col gap-6"
				:data-testid="`${testId}-${field.key}`"
			>
				<span class="text-sm font-medium text-gray-700">{{
					labels.footerField(variant.key, field.key, field.label)
				}}</span>
				<!-- wraps: the editor's page settings sidebar is narrow -->
				<div class="flex flex-wrap items-center gap-12">
					<div
						class="flex size-64 shrink-0 items-center justify-center overflow-hidden rounded border border-dashed border-gray-300 bg-gray-50 text-center"
					>
						<img
							v-if="imageOf(field.key)"
							:src="imageOf(field.key)!.url"
							:alt="imageOf(field.key)!.alt"
							class="max-h-full max-w-full object-contain"
							:class="{ 'opacity-50': overriding && !get(field.key) }"
						/>
						<span
							v-else
							class="text-xs text-gray-400"
							>{{ t('admin.config.noneSelected') }}</span
						>
					</div>
					<div class="flex min-w-0 flex-col items-start gap-4">
						<span
							v-if="overriding && !get(field.key)"
							class="text-xs text-gray-500"
							>{{ t('admin.footer.siteImage') }}</span
						>
						<MediaActions
							:replace="!!get(field.key)"
							:on-error="(message: string) => emit('error', message)"
							@select="set(field.key, $event.id)"
						/>
						<button
							v-if="get(field.key)"
							type="button"
							class="cursor-pointer border-none bg-transparent p-0 text-xs text-red-600 hover:underline"
							:data-testid="`${testId}-${field.key}-remove`"
							@click="set(field.key, '')"
						>
							{{ overriding ? t('admin.footer.useSiteImage') : t('admin.remove') }}
						</button>
					</div>
				</div>
			</div>
		</template>
	</div>
</template>
