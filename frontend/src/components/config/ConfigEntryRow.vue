<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Button, Input, Select } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import { useConfigLabels } from '../../i18n/siteConfigLabels'
import {
	CONFIG_ADDRESS_PART_MAX,
	CONFIG_KEY_MAX,
	CONFIG_VALUE_MAX,
	type ConfigEntryValue,
	type ConfigGroupDef,
} from '../../lib/web-editor'
import SocialIcon from '../SocialIcon.vue'
import { applyChoice, entryChoices, presetOf, type EntryChoice } from './entryChoice'
import { INPUT_TYPES, TYPE_LABELS, valuePlaceholder } from './fieldInput'

/**
 * One entry of a site config group: what it is (a preset or a type, see entryChoice.ts), its title and its value. A
 * preset's title starts as the preset's name; a custom entry's title is its key. Address entries get four inputs.
 */
const props = defineProps<{
	group: ConfigGroupDef
	/** keys of the group's other entries */
	usedKeys: string[]
	required: boolean
	error: string
	first: boolean
	last: boolean
}>()
const entry = defineModel<ConfigEntryValue>({ required: true })
const emit = defineEmits<{ move: [delta: number]; remove: [] }>()

const { t } = useI18n()
const labels = useConfigLabels()

// not derived from the key: typing "email" as a custom title must not turn the row into the preset
const custom = ref(false)
/** Preset this row was loaded as or last switched to: offered again after a switch to a plain type. */
const ownPreset = ref<string>()
watch(
	entry,
	(e) => {
		ownPreset.value = presetOf(props.group, e.key)?.key
		custom.value = !ownPreset.value
	},
	{ immediate: true },
)

const preset = computed(() => (custom.value ? undefined : presetOf(props.group, entry.value.key)))
const presetName = computed(() => preset.value && labels.entry(props.group.key, preset.value.key, preset.value.label))

const choice = computed<EntryChoice>({
	get: (): EntryChoice => (preset.value ? `preset:${preset.value.key}` : `type:${entry.value.type}`),
	set(value: EntryChoice) {
		applyChoice(entry.value, props.group, value, presetName.value)
		custom.value = value.startsWith('type:')
		if (!custom.value) ownPreset.value = entry.value.key
	},
})
const choices = computed(() =>
	entryChoices(
		props.group,
		choice.value,
		props.usedKeys,
		{
			preset: (key, label) => labels.entry(props.group.key, key, label),
			type: (type) => t(TYPE_LABELS[type]),
		},
		ownPreset.value,
	),
)

const title = computed({
	get: () => (custom.value ? entry.value.key : (entry.value.title ?? presetName.value ?? '')),
	set(value) {
		if (custom.value) entry.value.key = value
		else entry.value.title = value === presetName.value ? null : value
	},
})
/** A preset's cleared title goes back to the default. */
function restoreTitle() {
	if (!custom.value && !entry.value.title?.trim()) entry.value.title = null
}

const social = computed(() => props.group.key === 'socials')
const choiceLabel = computed(() => t(social.value ? 'admin.config.platform' : 'admin.config.entryType'))

const addressParts = [
	{ key: 'street', label: 'admin.config.address.street', testId: 'config-address-street' },
	{ key: 'postalCode', label: 'admin.config.address.postalCode', testId: 'config-address-postal' },
	{ key: 'city', label: 'admin.config.address.city', testId: 'config-address-city' },
	{ key: 'country', label: 'admin.config.address.country', testId: 'config-address-country' },
] as const
</script>

<template>
	<li
		class="flex flex-col gap-6 border-b border-gray-100 pb-12 last:border-b-0 last:pb-0"
		data-testid="config-entry"
	>
		<div class="grid grid-cols-2 gap-8 md:grid-cols-[180px_200px_1fr_auto] md:items-start">
			<div class="flex min-w-0 items-center gap-8">
				<SocialIcon
					v-if="social"
					:name="entry.key"
					:size="20"
					class="text-gray-600"
				/>
				<Select
					v-model="choice"
					class="min-w-0 flex-1"
					:options="choices"
					:disabled="required"
					:title="required ? $t('admin.config.requiredEntry') : undefined"
					:aria-label="choiceLabel"
					data-testid="config-entry-type"
				/>
			</div>
			<Input
				v-model="title"
				:invalid="!!error"
				:maxlength="CONFIG_KEY_MAX"
				:placeholder="presetName ?? $t('admin.config.entryNamePlaceholder')"
				:aria-label="$t('admin.config.entryName')"
				data-testid="config-entry-title"
				@focusout="restoreTitle"
			/>

			<div
				v-if="entry.type === 'address' && entry.address"
				class="col-span-2 grid grid-cols-1 gap-8 sm:grid-cols-[120px_1fr] md:col-span-1"
			>
				<Input
					v-for="part in addressParts"
					:key="part.key"
					v-model="entry.address[part.key]"
					:class="{ 'sm:col-span-2': part.key === 'street' || part.key === 'country' }"
					:maxlength="CONFIG_ADDRESS_PART_MAX"
					:placeholder="$t(part.label)"
					:aria-label="$t(part.label)"
					:data-testid="part.testId"
				/>
			</div>
			<Input
				v-else-if="entry.type !== 'address'"
				v-model="entry.value"
				:type="INPUT_TYPES[entry.type]"
				class="col-span-2 md:col-span-1"
				:maxlength="CONFIG_VALUE_MAX"
				:placeholder="valuePlaceholder(entry.type, t)"
				:aria-label="$t('admin.config.entryValue')"
				data-testid="config-entry-value"
			/>

			<div class="col-span-2 flex items-center justify-end gap-2 md:col-span-1 md:pt-2">
				<Button
					variant="ghost"
					text="secondary"
					size="sm"
					square
					:disabled="first"
					:aria-label="$t('admin.moveUp')"
					@click="emit('move', -1)"
				>
					&#8593;
				</Button>
				<Button
					variant="ghost"
					text="secondary"
					size="sm"
					square
					:disabled="last"
					:aria-label="$t('admin.moveDown')"
					@click="emit('move', 1)"
				>
					&#8595;
				</Button>
				<Button
					variant="ghost"
					text="danger"
					size="sm"
					square
					:disabled="required"
					:title="required ? $t('admin.config.requiredEntry') : undefined"
					:aria-label="$t('admin.config.removeEntry')"
					data-testid="config-entry-remove"
					@click="emit('remove')"
				>
					&#10005;
				</Button>
			</div>
		</div>
		<p
			v-if="error"
			class="m-0 text-xs text-red-600"
		>
			{{ error }}
		</p>
	</li>
</template>
