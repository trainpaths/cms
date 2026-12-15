<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import { onBeforeRouteLeave } from 'vue-router'
import { nanoid } from 'nanoid'
import { Button, FormField, Input, Loading, Select, useToast, useUnsavedChanges } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import UnsavedDialog from '../../components/UnsavedDialog.vue'
import { useConfigLabels } from '../../i18n/siteConfigLabels'
import { getApiSiteConfig, putApiSiteConfig } from '../../api/sdk.gen'
import {
	CONFIG_MAX_ENTRIES,
	CONFIG_VALUE_MAX,
	errorMessage as describe,
	type ConfigEntryValue,
	type ConfigGroupDef,
	type ConfigPresetDef,
	type MediaRef,
	type SiteConfig,
} from '../../lib/web-editor'
import { emptyAddress } from '../../lib/siteConfig'
import ConfigImageField from '../../components/ConfigImageField.vue'
import ConfigEntryRow from '../../components/config/ConfigEntryRow.vue'
import FooterFields from '../../components/config/FooterFields.vue'
import { INPUT_TYPES, valuePlaceholder } from '../../components/config/fieldInput'
import { useInstanceStore } from '../../stores/instance'
import { useSiteConfigStore } from '../../stores/siteConfig'
import { useMediaStore } from '../../stores/media'

/**
 * The owner's site config, shaped by the instance config (`/api/public/instance` → siteConfig): fixed fields (firm
 * name...) and groups of entries (contact, socials...) the owner fills, adds, removes and reorders; the footer
 * variant of pages and of posts and each variant's site-wide content (instance config `footer.variants`).
 */
const toast = useToast()
const { t } = useI18n()
const labels = useConfigLabels()
const siteConfig = useSiteConfigStore()
const instance = useInstanceStore()
const schema = computed(() => instance.config.siteConfig)
const footers = computed(() => instance.config.footers)
const footerOptions = computed(() => footers.value.map((f) => ({ value: f.key, label: labels.footer(f.key, f.label) })))
const footersWithFields = computed(() => footers.value.filter((f) => f.fields.length > 0))
const media = useMediaStore()

const fields = ref<Record<string, string>>({})
const groups = ref<Record<string, ConfigEntryValue[]>>({})
const logo = ref<MediaRef | null>(null)
const icon = ref<MediaRef | null>(null)
const shareImage = ref<MediaRef | null>(null)
const footerPages = ref('')
const footerPosts = ref('')
const footerValues = ref<Record<string, Record<string, string>>>({})
const loaded = ref(false)
const loadFailed = ref(false)
const saving = ref(false)
const errorMessage = ref<string | null>(null)
const saved = ref('')

function snapshot(): string {
	const trim = (s: string) => s.trim()
	return JSON.stringify({
		fields: Object.fromEntries(Object.entries(fields.value).map(([k, v]) => [k, trim(v)])),
		groups: Object.fromEntries(
			Object.entries(groups.value).map(([k, entries]) => [
				k,
				entries.map((e) => ({ ...e, key: trim(e.key), value: trim(e.value) })),
			]),
		),
		logo: logo.value?.id ?? null,
		icon: icon.value?.id ?? null,
		shareImage: shareImage.value?.id ?? null,
		footer: footerBody(),
	})
}

/** Footer as saved: trimmed, empty values left out (the API drops them too). */
function footerBody() {
	const values = Object.fromEntries(
		Object.entries(footerValues.value)
			.map(([variant, fields]) => [
				variant,
				Object.fromEntries(Object.entries(fields).map(([k, v]) => [k, v.trim()]).filter(([, v]) => v)),
			])
			.filter(([, fields]) => Object.keys(fields as object).length > 0),
	)
	return { pages: footerPages.value, posts: footerPosts.value, values }
}

function apply(config: SiteConfig) {
	fields.value = { ...config.fields }
	groups.value = Object.fromEntries(
		Object.entries(config.groups).map(([k, entries]) => [
			k,
			entries.map(({ id, key, type, value, address }) => ({
				id,
				key,
				type,
				value,
				address: address ? { ...address } : null,
			})),
		]),
	)
	// the API sends every schema group; guard anyway so the add buttons always have a list to push to
	for (const group of schema.value.groups) groups.value[group.key] ??= []
	logo.value = config.logo ?? null
	icon.value = config.icon ?? null
	shareImage.value = config.shareImage ?? null
	media.seed(config.footer.media)
	footerPages.value = config.footer.pages
	footerPosts.value = config.footer.posts
	footerValues.value = Object.fromEntries(footers.value.map((f) => [f.key, { ...config.footer.values[f.key] }]))
	saved.value = snapshot()
}

onMounted(async () => {
	try {
		apply((await getApiSiteConfig()).data)
		loaded.value = true
	} catch {
		loadFailed.value = true
	}
})

const dirty = computed(() => loaded.value && snapshot() !== saved.value)

/** Problems the API would reject anyway; shown inline, block saving. */
const fieldErrors = computed(() =>
	Object.fromEntries(
		schema.value.fields.map((f) => [f.key, f.required && !fields.value[f.key]?.trim() ? t('admin.config.required') : '']),
	),
)
const entryErrors = computed(() =>
	Object.fromEntries(
		schema.value.groups.map((group) => {
			const seen = new Set<string>()
			const errors = (groups.value[group.key] ?? []).map((entry) => {
				const key = entry.key.trim().toLowerCase()
				if (!key) return t('admin.config.nameRequired')
				if (seen.has(key)) return t('admin.config.nameTwice')
				seen.add(key)
				return ''
			})
			return [group.key, errors]
		}),
	),
)
const valid = computed(
	() =>
		Object.values(fieldErrors.value).every((e) => !e) &&
		Object.values(entryErrors.value).every((errors) => errors.every((e) => !e)),
)

const presetOf = (group: ConfigGroupDef, key: string) => group.presets.find((p) => p.key === key)
const entriesOf = (group: ConfigGroupDef) => groups.value[group.key] ?? []
const unusedPresets = (group: ConfigGroupDef) =>
	group.presets.filter((p) => !entriesOf(group).some((e) => e.key === p.key))
const full = (group: ConfigGroupDef) => entriesOf(group).length >= CONFIG_MAX_ENTRIES

function addPreset(group: ConfigGroupDef, preset: ConfigPresetDef) {
	entriesOf(group).push({
		id: nanoid(10),
		key: preset.key,
		type: preset.type,
		value: '',
		address: preset.type === 'address' ? emptyAddress() : null,
	})
}

function addCustom(group: ConfigGroupDef) {
	entriesOf(group).push({ id: nanoid(10), key: '', type: 'text', value: '', address: null })
}

function move(group: ConfigGroupDef, index: number, delta: number) {
	const entries = entriesOf(group)
	const [entry] = entries.splice(index, 1)
	entries.splice(index + delta, 0, entry!)
}

/** Returns whether the config is saved afterwards (the unsaved-changes dialog continues only then). */
async function save(): Promise<boolean> {
	if (!valid.value || saving.value) return false
	saving.value = true
	errorMessage.value = null
	try {
		const { data: config } = await putApiSiteConfig({
			body: {
				fields: fields.value,
				groups: groups.value,
				logoMediaId: logo.value?.id ?? null,
				iconMediaId: icon.value?.id ?? null,
				shareImageMediaId: shareImage.value?.id ?? null,
				footer: footerBody(),
			},
		})
		apply(config)
		siteConfig.set(config)
		toast.toast({ message: t('admin.config.saved'), type: 'success' })
		return true
	} catch (err: unknown) {
		errorMessage.value = describe(err, t('admin.config.saveFailed'))
		return false
	} finally {
		saving.value = false
	}
}

const unsaved = useUnsavedChanges(dirty, save)
onBeforeRouteLeave(() => unsaved.confirmLeave())
</script>

<template>
	<div class="mx-auto max-w-5xl px-16 py-24 font-sans">
		<div class="mb-4 flex items-center justify-between gap-12">
			<h1 class="m-0 text-2xl text-gray-900">{{ $t('admin.nav.configuration') }}</h1>
			<div
				v-if="loaded"
				class="flex items-center gap-12"
			>
				<span
					v-if="dirty"
					class="text-xs text-gray-500"
					>{{ $t('admin.unsavedChanges') }}</span
				>
				<Button
					:loading="saving"
					:disabled="!dirty || !valid"
					data-testid="config-save"
					@click="save"
				>
					{{ $t('common.save') }}
				</Button>
			</div>
		</div>
		<p class="mb-16 text-xs text-gray-500">{{ $t('admin.config.intro') }}</p>

		<div
			v-if="errorMessage"
			class="mb-16 flex items-center justify-between gap-12 rounded-md border border-red-200 bg-red-50 px-16 py-8 text-sm text-red-700"
			role="alert"
		>
			<span>{{ errorMessage }}</span>
			<button
				type="button"
				class="cursor-pointer border-none bg-transparent text-red-400 hover:text-red-600"
				:aria-label="$t('admin.dismiss')"
				@click="errorMessage = null"
			>
				&#10005;
			</button>
		</div>

		<p
			v-if="loadFailed"
			class="text-sm text-red-600"
		>
			{{ $t('admin.config.loadFailed') }}
		</p>
		<Loading
			v-else-if="!loaded"
			:label="$t('admin.config.loading')"
		/>

		<div
			v-else
			class="flex flex-col gap-16"
		>
			<section
				v-if="schema.fields.length"
				class="grid grid-cols-1 gap-16 rounded-lg border border-gray-200 bg-white p-16 shadow-xs md:grid-cols-2"
				data-testid="config-fields"
			>
				<FormField
					v-for="field in schema.fields"
					:key="field.key"
					:label="labels.field(field.key, field.label)"
					:required="field.required"
					:error="fieldErrors[field.key] || undefined"
				>
					<Input
						v-model="fields[field.key]"
						:type="field.type === 'address' ? 'text' : INPUT_TYPES[field.type]"
						:maxlength="CONFIG_VALUE_MAX"
						:placeholder="field.type === 'address' ? '' : valuePlaceholder(field.type, t)"
						:data-testid="`config-field-${field.key}`"
					/>
				</FormField>
			</section>

			<section
				v-for="group in schema.groups"
				:key="group.key"
				class="rounded-lg border border-gray-200 bg-white p-16 shadow-xs"
				:data-testid="`config-group-${group.key}`"
			>
				<h2 class="m-0 mb-12 text-base font-semibold text-gray-900">{{ labels.group(group.key, group.label) }}</h2>
				<p
					v-if="!entriesOf(group).length"
					class="m-0 mb-12 text-sm text-gray-400"
				>
					{{ $t('admin.config.noEntries') }}
				</p>
				<ul class="m-0 flex list-none flex-col gap-12 p-0">
					<!-- the row edits the entry object in place (it's this list's element), no update event needed -->
					<ConfigEntryRow
						v-for="(entry, index) in entriesOf(group)"
						:key="entry.id"
						:model-value="entry"
						:group="group.key"
						:preset="presetOf(group, entry.key)"
						:required="group.required.includes(entry.key)"
						:error="entryErrors[group.key]?.[index] ?? ''"
						:first="index === 0"
						:last="index === entriesOf(group).length - 1"
						@move="move(group, index, $event)"
						@remove="entriesOf(group).splice(index, 1)"
					/>
				</ul>
				<div class="mt-12 flex flex-wrap gap-8">
					<button
						v-for="preset in unusedPresets(group)"
						:key="preset.key"
						type="button"
						class="cursor-pointer rounded border border-dashed border-gray-300 bg-white px-12 py-6 text-sm text-gray-700 hover:border-primary hover:text-primary disabled:cursor-not-allowed disabled:opacity-60"
						:disabled="full(group)"
						:data-testid="`config-add-${preset.key}`"
						@click="addPreset(group, preset)"
					>
						+ {{ labels.entry(group.key, preset.key, preset.label) }}
					</button>
					<button
						v-if="group.allowCustom"
						type="button"
						class="cursor-pointer rounded border border-dashed border-gray-300 bg-white px-12 py-6 text-sm text-gray-700 hover:border-primary hover:text-primary disabled:cursor-not-allowed disabled:opacity-60"
						:disabled="full(group)"
						data-testid="config-add-custom"
						@click="addCustom(group)"
					>
						{{ $t('admin.config.addCustom') }}
					</button>
				</div>
			</section>

			<section
				v-if="footers.length > 1 || footersWithFields.length"
				class="flex flex-col gap-16 rounded-lg border border-gray-200 bg-white p-16 shadow-xs"
				data-testid="config-footer"
			>
				<div>
					<h2 class="m-0 text-base font-semibold text-gray-900">{{ $t('admin.footer.title') }}</h2>
					<p class="m-0 mt-2 text-xs text-gray-500">{{ $t('admin.footer.configHint') }}</p>
				</div>
				<div
					v-if="footers.length > 1"
					class="grid grid-cols-1 gap-16 md:grid-cols-2"
				>
					<FormField :label="$t('admin.footer.pages')">
						<Select
							v-model="footerPages"
							:options="footerOptions"
							data-testid="config-footer-pages"
						/>
					</FormField>
					<FormField :label="$t('admin.footer.posts')">
						<Select
							v-model="footerPosts"
							:options="footerOptions"
							data-testid="config-footer-posts"
						/>
					</FormField>
				</div>
				<div
					v-for="variant in footersWithFields"
					:key="variant.key"
					class="flex flex-col gap-12 border-t border-gray-100 pt-16"
				>
					<h3
						v-if="footers.length > 1"
						class="m-0 text-sm font-semibold text-gray-900"
					>
						{{ labels.footer(variant.key, variant.label) }}
					</h3>
					<FooterFields
						v-model="footerValues[variant.key]!"
						:variant="variant"
						:test-id="`config-footer-${variant.key}`"
						@error="errorMessage = $event"
					/>
				</div>
			</section>

			<div class="grid grid-cols-1 gap-16 md:grid-cols-3">
				<ConfigImageField
					v-model="logo"
					:title="$t('admin.config.logo')"
					:hint="$t('admin.config.logoHint')"
					test-id="config-logo"
					@error="errorMessage = $event"
				/>
				<ConfigImageField
					v-model="icon"
					:title="$t('admin.config.icon')"
					:hint="$t('admin.config.iconHint')"
					test-id="config-icon"
					@error="errorMessage = $event"
				/>
				<ConfigImageField
					v-model="shareImage"
					:title="$t('admin.config.shareImage')"
					:hint="$t('admin.config.shareImageHint')"
					test-id="config-share-image"
					@error="errorMessage = $event"
				/>
			</div>
		</div>
	</div>
	<UnsavedDialog
		v-if="unsaved.prompting.value"
		:saving="saving"
		:can-save="valid"
		@save="unsaved.answer('save')"
		@discard="unsaved.answer('discard')"
		@cancel="unsaved.answer('cancel')"
	/>
</template>
