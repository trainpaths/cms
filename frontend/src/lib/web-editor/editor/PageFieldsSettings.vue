<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Checkbox, FormField, InfoTip, Input, Select } from '@trainpaths/nb-ui'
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
 * The instance's page fields (`cms.config.json` → `pageFields`), saved with the page's content: a section per `group`, the
 * others under "More settings". Empty = no value: what the field's `default` says, else up to the instance.
 */
const store = useEditorStore()
const { t } = useI18n()
const labels = useConfigLabels()
const media = useMediaStore()

const sections = computed(() => {
	const byGroup = new Map<string, PageFieldDef[]>()
	for (const field of useInstanceStore().config.pageFields) {
		const group = field.group ?? ''
		byGroup.set(group, [...(byGroup.get(group) ?? []), field])
	}
	return [...byGroup].map(([group, fields]) => ({
		group,
		title: group ? labels.pageFieldGroup(fields[0]!.key, group) : t('editor.page.fields'),
		fields,
	}))
})

const value = (key: string) => store.pageFields[key] ?? ''
const fallback = (field: PageFieldDef) => (store.pageKind === 'post' && field.postDefault) || field.default || ''
const options = (field: PageFieldDef) => [
	...(field.default ? [] : [{ value: '', label: t('editor.page.fieldNone') }]),
	...field.options.map((o) => ({ value: o.value, label: labels.pageFieldOption(field.key, o.value, o.label) })),
]
</script>

<template>
	<SettingsSection
		v-for="section in sections"
		:key="section.group"
		:title="section.title"
	>
		<div
			class="flex flex-col gap-12"
			data-testid="page-fields"
		>
			<template
				v-for="field in section.fields"
				:key="field.key"
			>
				<div
					v-if="field.type === 'checkbox'"
					class="flex items-center gap-4"
				>
					<Checkbox
						class="flex-1"
						:model-value="(value(field.key) || fallback(field)) === 'true'"
						:label="labels.pageField(field.key, field.label)"
						label-position="start"
						:data-testid="`page-field-${field.key}`"
						@update:model-value="store.setPageField(field.key, String($event))"
					/>
					<InfoTip
						v-if="field.hint"
						:text="labels.pageFieldHint(field.key, field.hint)"
					/>
				</div>
				<FormField
					v-else
					:label="labels.pageField(field.key, field.label)"
					:info="field.hint ? labels.pageFieldHint(field.key, field.hint) : undefined"
				>
					<Select
						v-if="field.type === 'select'"
						:model-value="value(field.key) || fallback(field)"
						:options="options(field)"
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
						<MediaActions
							:replace="!!value(field.key)"
							:removable="!!value(field.key)"
							:on-error="(message: string) => (store.errorMessage = message)"
							@select="store.setPageField(field.key, $event.id)"
							@remove="store.setPageField(field.key, '')"
						/>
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
			</template>
		</div>
	</SettingsSection>
</template>
