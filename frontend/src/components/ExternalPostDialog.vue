<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { getApiPagesById, postApiPages, putApiPagesById } from '../api/sdk.gen'
import type { UpdatePageRequest } from '../api/types.gen'
import { errorMessage, type PageDetail, type PageSummary } from '../lib/web-editor'
import { webAddress, type ExternalPostContent } from '../lib/externalLink'
import { useMediaStore } from '../stores/media'
import { usePagesStore } from '../stores/pages'
import { useTagsStore } from '../stores/tags'
import ExternalPostFields from './ExternalPostFields.vue'
import PageSettingsModal from './PageSettingsModal.vue'

/**
 * Posts-list modal of an external post: its card (ExternalPostFields), publish status and tags. It has no page and no
 * editor, so a published one's changes go live with the save. `page` null: a new one.
 */
const props = defineProps<{ page: PageSummary | null }>()
const emit = defineEmits<{ close: [] }>()

const pages = usePagesStore()
const media = useMediaStore()
const tagsStore = useTagsStore()
const { t } = useI18n()
/** What the API has. A new post gets it with the first request of a save: when the second fails, a retry repeats only that. */
const stored = ref<PageDetail | null>(null)
const card = ref<ExternalPostContent>({ url: '', title: '', description: '', heroMediaId: '' })
const published = ref(true)
const tags = ref<string[]>([])
const loading = ref(!!props.page)
const saving = ref(false)
const error = ref<string | null>(null)
const valid = computed(() => !!card.value.title.trim() && !!webAddress(card.value.url))

/** Always fresh, status and tags too: saving what the list had could undo a change made elsewhere. */
async function load(id: string) {
	try {
		const { data } = await getApiPagesById({ path: { id } })
		pages.remember(data)
		media.seed(data.media)
		card.value = {
			url: data.externalUrl ?? '',
			title: data.title,
			description: data.metaDescription,
			heroMediaId: data.heroMediaId ?? '',
		}
		published.value = data.status === 'published'
		tags.value = [...data.tags]
		stored.value = data
		loading.value = false
	} catch (err: unknown) {
		error.value = errorMessage(err, t('editor.errors.load'))
	}
}
onMounted(() => props.page && load(props.page.id))

async function create(): Promise<PageDetail> {
	const body = { title: card.value.title.trim(), externalUrl: webAddress(card.value.url), kind: 'post' as const }
	const { data } = await postApiPages({ body })
	pages.add(data)
	return data
}

/** What differs from the stored post. */
function changes(post: PageDetail): UpdatePageRequest {
	const body: UpdatePageRequest = {}
	const [title, url, description] = [
		card.value.title.trim(),
		webAddress(card.value.url),
		card.value.description.trim(),
	]
	if (title !== post.title) body.title = title
	if (url !== post.externalUrl) body.externalUrl = url
	if (description !== post.metaDescription) body.metaDescription = description
	if (card.value.heroMediaId !== (post.heroMediaId ?? '')) body.heroMediaId = card.value.heroMediaId
	const live = post.status === 'published'
	const cardChanged = Object.keys(body).length > 0 || post.hasUnpublishedChanges
	if (published.value !== live || (live && cardChanged)) body.status = published.value ? 'published' : 'draft'
	if (JSON.stringify(tags.value) !== JSON.stringify(post.tags)) body.tags = tags.value
	return body
}

async function save() {
	if (loading.value || !valid.value || saving.value) return
	saving.value = true
	error.value = null
	try {
		stored.value ??= await create()
		const body = changes(stored.value)
		if (Object.keys(body).length) {
			const { data } = await putApiPagesById({ path: { id: stored.value.id }, body })
			pages.applySaved(data, {
				metaDescription: card.value.description.trim(),
				heroMediaId: card.value.heroMediaId || null,
			})
			if (body.tags) tagsStore.refresh()
		}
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
		:title="page?.title ?? $t('admin.posts.externalTitle')"
		:published-hint="published ? $t('admin.posts.shown') : $t('admin.pages.draftHint')"
		:valid="valid"
		:saving="saving"
		:error="error"
		:loading="loading"
		data-testid="external-post-dialog"
		@save="save"
		@close="emit('close')"
	>
		<p class="m-0 text-gray-600">{{ $t('admin.posts.externalHint') }}</p>
		<ExternalPostFields
			v-model="card"
			@error="error = $event"
		/>
	</PageSettingsModal>
</template>
