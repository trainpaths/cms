<script setup lang="ts">
import { onMounted } from 'vue'
import { Alert, Button, InfoTip, Loading, Modal, Switch, TagInput } from '@trainpaths/nb-ui'
import { TAG_MAX_LENGTH, TAGS_PER_PAGE, normalizeTag } from '../lib/web-editor'
import { useTagsStore } from '../stores/tags'

/**
 * Frame of the pages-list modals (PageEditDialog, ExternalPostDialog): their own fields (slot), then published and tags,
 * the error and the buttons. Mounted with v-if: always open.
 */
defineProps<{
	title: string
	/** What this is about: info icon next to the title. */
	info?: string
	/** Info icon next to the published switch. */
	publishedHint: string
	valid: boolean
	saving: boolean
	error: string | null
	/** No fields yet: what is typed now would be overwritten. */
	loading?: boolean
}>()
const published = defineModel<boolean>('published', { required: true })
const tags = defineModel<string[]>('tags', { required: true })
const emit = defineEmits<{ save: []; close: [] }>()

const tagsStore = useTagsStore()
onMounted(() => tagsStore.load())
</script>

<template>
	<Modal
		:open="true"
		:title="title"
		:persistent="saving"
		@close="emit('close')"
	>
		<template #header>
			<span class="inline-flex items-center gap-6">
				{{ title }}
				<InfoTip
					v-if="info"
					:text="info"
				/>
			</span>
		</template>
		<!-- submit button sits in the footer, outside the form -->
		<form
			id="page-settings-form"
			class="flex flex-col gap-16"
			@submit.prevent="emit('save')"
		>
			<Loading
				v-if="loading && !error"
				:label="$t('common.loading')"
			/>
			<template v-else-if="!loading">
				<slot />
				<div class="flex items-center gap-8">
					<Switch
						v-model="published"
						:label="$t('admin.status.published')"
						data-testid="page-edit-published"
					/>
					<InfoTip :text="publishedHint" />
				</div>
				<!-- not FormField: TagInput doesn't take its label id -->
				<div class="flex flex-col gap-4">
					<span class="text-sm font-medium text-black">{{ $t('admin.pages.tags') }}</span>
					<TagInput
						v-model="tags"
						:suggestions="tagsStore.names"
						:popular="tagsStore.popular"
						:max="TAGS_PER_PAGE"
						:max-length="TAG_MAX_LENGTH"
						:normalize="normalizeTag"
						:label="$t('admin.pages.tags')"
					/>
				</div>
			</template>
			<Alert
				v-if="error"
				type="error"
			>
				{{ error }}
			</Alert>
		</form>
		<template #footer>
			<Button
				variant="outline"
				:disabled="saving"
				@click="emit('close')"
			>
				{{ $t('common.cancel') }}
			</Button>
			<Button
				type="submit"
				form="page-settings-form"
				:loading="saving"
				:disabled="loading || !valid"
				data-testid="page-edit-save"
			>
				{{ $t('common.save') }}
			</Button>
		</template>
	</Modal>
</template>
