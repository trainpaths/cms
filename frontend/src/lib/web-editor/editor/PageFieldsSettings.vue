<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { FormField, Input, Select } from '@trainpaths/nb-ui'
import SettingsSection from './SettingsSection.vue'
import MediaActions from '../media/MediaActions.vue'
import MediaImage from '../../../components/MediaImage.vue'
import { CONFIG_VALUE_MAX } from '../limits'
import type { PageFieldDef } from '../core/types'
import { useConfigLabels } from '../../../i18n/siteConfigLabels'
import { useEditorStore } from '../../../stores/editor'
import { useInstanceStore } from '../../../stores/instance'
import { useMediaStore } from '../../../stores/media'

/**
 * The instance's page fields (`cms.config.json` → `pageFields`), saved with the page's content. Empty = no value: the
 * instance decides what that means (its default). Hidden when the instance declares none.
 */
const store = useEditorStore()
const { t } = useI18n()
const labels = useConfigLabels()
const media = useMediaStore()
const fields = computed(() => useInstanceStore().config.pageFields)

const value = (key: string) => store.pageFields[key] ?? ''
const options = (field: PageFieldDef) => [
	{ value: '', label: t('editor.page.fieldNone') },
	...field.options.map((o) => ({ value: o.value, label: labels.pageFieldOption(field.key, o.value, o.label) })),
]
const checkboxOptions = computed(() => [
	{ value: '', label: t('editor.page.fieldNone') },
	{ value: 'true', label: t('editor.page.fieldYes') },
	{ value: 'false', label: t('editor.page.fieldNo') },
])
</script>

<template>
	<SettingsSection
		v-if="fields.length"
		:title="$t('editor.page.fields')"
	>
		<div
			class="flex flex-col gap-12"
			data-testid="page-fields"
		>
			<FormField
				v-for="field in fields"
				:key="field.key"
				:label="labels.pageField(field.key, field.label)"
				:info="field.hint ? labels.pageFieldHint(field.key, field.hint) : undefined"
			>
				<Select
					v-if="field.type === 'select' || field.type === 'checkbox'"
					:model-value="value(field.key)"
					:options="field.type === 'select' ? options(field) : checkboxOptions"
					:data-testid="`page-field-${field.key}`"
					@update:model-value="store.setPageField(field.key, String($event ?? ''))"
				/>
				<!-- wraps: the sidebar is narrow -->
				<div
					v-else-if="field.type === 'image'"
					class="flex flex-wrap items-center gap-12"
					:data-testid="`page-field-${field.key}`"
				>
					<div
						class="flex size-64 shrink-0 items-center justify-center overflow-hidden rounded border border-dashed border-gray-300 bg-gray-50"
					>
						<MediaImage
							v-if="value(field.key)"
							:media="media.get(value(field.key))"
							:fit="[64, 64]"
							class="max-h-full max-w-full object-contain"
						/>
					</div>
					<div class="flex min-w-0 flex-col items-start gap-4">
						<MediaActions
							:replace="!!value(field.key)"
							:on-error="(message: string) => (store.errorMessage = message)"
							@select="store.setPageField(field.key, $event.id)"
						/>
						<button
							v-if="value(field.key)"
							type="button"
							class="cursor-pointer border-none bg-transparent p-0 text-xs text-red-600 hover:underline"
							:data-testid="`page-field-${field.key}-remove`"
							@click="store.setPageField(field.key, '')"
						>
							{{ $t('admin.remove') }}
						</button>
					</div>
				</div>
				<!-- text: written on blur; own keys: Ctrl+Z before that is the input's -->
				<Input
					v-else
					data-own-keys
					:model-value="value(field.key)"
					:maxlength="CONFIG_VALUE_MAX"
					:data-testid="`page-field-${field.key}`"
					@change="store.setPageField(field.key, ($event.target as HTMLInputElement).value.trim())"
				/>
			</FormField>
		</div>
	</SettingsSection>
</template>
