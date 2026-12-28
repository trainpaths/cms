<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { Alert, Button, FormField, Input, Modal, Switch, TagInput } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import { getApiPagesById, postApiPages, putApiPagesById } from '../api/sdk.gen'
import type { UpdatePageRequest } from '../api/types.gen'
import { TAG_MAX_LENGTH, TAGS_PER_PAGE, errorMessage, normalizeTag, type PageSummary } from '../lib/web-editor'
import { webAddress, type ExternalPostContent } from '../lib/externalLink'
import { useMediaStore } from '../stores/media'
import { usePagesStore } from '../stores/pages'
import { useTagsStore } from '../stores/tags'
import ExternalPostFields from './ExternalPostFields.vue'

/**
 * Pages-list modal: slug, publish status and tags of one page. Save sends only what changed, in one PUT (all or
 * nothing). An external post has no page and no editor: instead of the slug its card is edited here (ExternalPostFields),
 * and a published one's changes go live with the save. `page` null: a new external post.
 */
const props = defineProps<{ page: PageSummary | null }>()
const emit = defineEmits<{ close: [] }>()

const pages = usePagesStore()
const { t } = useI18n()
const tagsStore = useTagsStore()
// what is stored; a new external post gets one with the first save, a failed second request then only repeats the PUT
const page = ref(props.page)
const external = !props.page || !!props.page.externalUrl
const slug = ref(props.page?.slug ?? '')
const published = ref(!props.page || props.page.status === 'published')
const tags = ref([...(props.page?.tags ?? [])])
const saving = ref(false)
const error = ref<string | null>(null)

const media = useMediaStore()
const card = ref<ExternalPostContent>({ url: '', title: '', description: '', heroMediaId: '' })
const storedCard = ref({ ...card.value })
const loading = ref(external && !!props.page)
async function loadCard(id: string) {
	try {
		// always fresh: the list has neither description nor image, a cached detail may be old
		const { data } = await getApiPagesById({ path: { id } })
		pages.remember(data)
		media.seed(data.media)
		card.value = {
			url: data.externalUrl ?? '',
			title: data.title,
			description: data.metaDescription,
			heroMediaId: data.heroMediaId ?? '',
		}
		storedCard.value = { ...card.value }
		loading.value = false
	} catch (err: unknown) {
		error.value = errorMessage(err, t('editor.errors.load'))
	}
}

// same rule as the API's PageSlugs.Validate (reserved slugs are left to the API)
const normalizedSlug = computed(() => slug.value.trim().toLowerCase())
const slugError = computed(() =>
	external || (/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(normalizedSlug.value) && normalizedSlug.value.length <= 100)
		? null
		: t('admin.pages.slugRule'),
)
const valid = computed(() =>
	external ? !loading.value && !!card.value.title.trim() && !!webAddress(card.value.url) : !slugError.value,
)

/** What differs from the stored page. */
function changes(stored: PageSummary): UpdatePageRequest {
	const body: UpdatePageRequest = {}
	if (external) {
		const { url, title, description, heroMediaId } = card.value
		if (title.trim() !== storedCard.value.title) body.title = title.trim()
		if (webAddress(url) !== storedCard.value.url) body.externalUrl = webAddress(url)
		if (description.trim() !== storedCard.value.description) body.metaDescription = description.trim()
		if (heroMediaId !== storedCard.value.heroMediaId) body.heroMediaId = heroMediaId
	} else if (normalizedSlug.value !== stored.slug) body.slug = normalizedSlug.value
	const live = stored.status === 'published'
	// no editor to publish them in: changes to a published card go live with it
	const publishCard = external && live && (Object.keys(body).length > 0 || stored.hasUnpublishedChanges)
	if (published.value !== live || (published.value && publishCard))
		body.status = published.value ? 'published' : 'draft'
	if (JSON.stringify(tags.value) !== JSON.stringify(stored.tags)) body.tags = tags.value
	return body
}

async function create(): Promise<PageSummary> {
	const [title, externalUrl] = [card.value.title.trim(), webAddress(card.value.url)]
	const { data } = await postApiPages({ body: { title, externalUrl, kind: 'post' } })
	pages.add(data)
	storedCard.value = { url: data.externalUrl ?? '', title: data.title, description: '', heroMediaId: '' }
	const { blocks: _blocks, media: _media, ...summary } = data
	return { ...summary, blockCount: 0 }
}

onMounted(() => {
	tagsStore.load()
	if (external && props.page) loadCard(props.page.id)
})

async function save() {
	if (!valid.value || saving.value) return
	saving.value = true
	error.value = null
	try {
		page.value ??= await create()
		const { id } = page.value
		const body = changes(page.value)
		if (Object.keys(body).length > 0) {
			const { data: saved } = await putApiPagesById({ path: { id }, body })
			pages.applySaved(saved, {
				...(body.metaDescription != null && { metaDescription: body.metaDescription }),
				...(body.heroMediaId != null && { heroMediaId: body.heroMediaId || null }),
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
	<!-- mounted with v-if by the list: always open; submit button sits in the footer, outside the form -->
	<Modal
		:open="true"
		:title="props.page?.title ?? $t('admin.posts.externalTitle')"
		:persistent="saving"
		:data-testid="external ? 'external-post-dialog' : 'page-edit-dialog'"
		@close="emit('close')"
	>
		<form
			id="page-edit-form"
			class="flex flex-col gap-16"
			@submit.prevent="save"
		>
			<template v-if="external">
				<p class="m-0 text-gray-600">{{ $t('admin.posts.externalHint') }}</p>
				<ExternalPostFields
					v-model="card"
					@error="error = $event"
				/>
			</template>
			<FormField
				v-else
				:label="$t('admin.pages.slug')"
				:error="slugError ?? undefined"
				:hint="page?.locked ? $t('admin.pages.lockedSlug') : undefined"
			>
				<Input
					v-model="slug"
					maxlength="100"
					autofocus
					:disabled="page?.locked"
					data-testid="page-edit-slug"
				>
					<template #prefix>/</template>
				</Input>
			</FormField>
			<Switch
				v-model="published"
				:label="$t('admin.status.published')"
				:description="
					!published
						? $t('admin.pages.draftHint')
						: external
							? $t('admin.posts.shown')
							: $t('admin.pages.liveAt', { slug: normalizedSlug })
				"
				data-testid="page-edit-published"
			/>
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
				form="page-edit-form"
				:loading="saving"
				:disabled="!valid"
				data-testid="page-edit-save"
			>
				{{ $t('common.save') }}
			</Button>
		</template>
	</Modal>
</template>
