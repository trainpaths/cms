<script setup lang="ts">
import { computed, ref } from 'vue'
import { FormField, Input } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import { putApiPagesById } from '../api/sdk.gen'
import type { UpdatePageRequest } from '../api/types.gen'
import { errorMessage, type PageSummary } from '../lib/web-editor'
import { usePagesStore } from '../stores/pages'
import { useTagsStore } from '../stores/tags'
import PageSettingsModal from './PageSettingsModal.vue'

/**
 * Pages-list modal: slug, publish status and tags of one page. Save sends only what changed, in one PUT (all or
 * nothing). External posts have their own (ExternalPostDialog).
 */
const props = defineProps<{ page: PageSummary }>()
const emit = defineEmits<{ close: [] }>()

const pages = usePagesStore()
const { t } = useI18n()
const tagsStore = useTagsStore()
const slug = ref(props.page.slug)
const published = ref(props.page.status === 'published')
const tags = ref([...props.page.tags])
const saving = ref(false)
const error = ref<string | null>(null)

// same rule as the API's PageSlugs.Validate (reserved slugs are left to the API)
const normalizedSlug = computed(() => slug.value.trim().toLowerCase())
const slugError = computed(() =>
	/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(normalizedSlug.value) && normalizedSlug.value.length <= 100
		? null
		: t('admin.pages.slugRule'),
)

function changes(): UpdatePageRequest {
	const body: UpdatePageRequest = {}
	if (normalizedSlug.value !== props.page.slug) body.slug = normalizedSlug.value
	if (published.value !== (props.page.status === 'published')) body.status = published.value ? 'published' : 'draft'
	if (JSON.stringify(tags.value) !== JSON.stringify(props.page.tags)) body.tags = tags.value
	return body
}

async function save() {
	if (slugError.value || saving.value) return
	const body = changes()
	if (!Object.keys(body).length) return emit('close')
	saving.value = true
	error.value = null
	try {
		pages.applySaved((await putApiPagesById({ path: { id: props.page.id }, body })).data)
		if (body.tags) tagsStore.refresh()
		emit('close')
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.pages.saveFailed'))
	} finally {
		saving.value = false
	}
}
</script>

<template>
	<PageSettingsModal
		v-model:published="published"
		v-model:tags="tags"
		:title="page.title"
		:published-hint="published ? $t('admin.pages.liveAt', { slug: normalizedSlug }) : $t('admin.pages.draftHint')"
		:valid="!slugError"
		:saving="saving"
		:error="error"
		data-testid="page-edit-dialog"
		@save="save"
		@close="emit('close')"
	>
		<FormField
			:label="$t('admin.pages.slug')"
			:error="slugError ?? undefined"
			:hint="page.locked ? $t('admin.pages.lockedSlug') : undefined"
		>
			<Input
				v-model="slug"
				maxlength="100"
				autofocus
				:disabled="page.locked"
				data-testid="page-edit-slug"
			>
				<template #prefix>/</template>
			</Input>
		</FormField>
	</PageSettingsModal>
</template>
