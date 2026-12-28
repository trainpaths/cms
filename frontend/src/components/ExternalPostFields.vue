<script setup lang="ts">
import { computed } from 'vue'
import { FormField, Input, Textarea } from '@trainpaths/nb-ui'
import MediaActions from '../lib/web-editor/media/MediaActions.vue'
import { EXTERNAL_URL_MAX, META_DESCRIPTION_MAX, PAGE_TITLE_MAX } from '../lib/web-editor/limits'
import { webAddress, type ExternalPostContent } from '../lib/externalLink'
import { useMediaStore } from '../stores/media'
import MediaImage from './MediaImage.vue'

/** The card of an external post: image, link, title, description (ExternalPostDialog). */
const model = defineModel<ExternalPostContent>({ required: true })
const emit = defineEmits<{ error: [message: string] }>()

const media = useMediaStore()
const image = computed(() => (model.value.heroMediaId ? media.get(model.value.heroMediaId) : null))
const patch = (value: Partial<ExternalPostContent>) => (model.value = { ...model.value, ...value })
</script>

<template>
	<div class="flex flex-col gap-4">
		<span class="text-sm font-medium text-black">{{ $t('admin.posts.image') }}</span>
		<div class="flex items-center gap-12">
			<div
				class="flex h-80 w-120 shrink-0 items-center justify-center overflow-hidden rounded border border-dashed border-gray-300 bg-gray-50"
			>
				<MediaImage
					v-if="image"
					:media="image"
					sizes="120px"
					class="size-full object-cover"
					data-testid="external-post-image"
				/>
				<span
					v-else
					class="text-xs text-gray-400"
					>{{ $t('admin.config.noneSelected') }}</span
				>
			</div>
			<div class="flex flex-col items-start gap-6">
				<MediaActions
					:replace="!!model.heroMediaId"
					:on-error="(message: string) => emit('error', message)"
					@select="patch({ heroMediaId: $event.id })"
				/>
				<button
					v-if="model.heroMediaId"
					type="button"
					class="cursor-pointer border-none bg-transparent p-0 text-xs text-red-600 hover:underline"
					data-testid="external-post-image-remove"
					@click="patch({ heroMediaId: '' })"
				>
					{{ $t('admin.remove') }}
				</button>
			</div>
		</div>
	</div>
	<FormField
		:label="$t('admin.posts.link')"
		:error="model.url.trim() && !webAddress(model.url) ? $t('admin.posts.linkRule') : undefined"
	>
		<Input
			:model-value="model.url"
			type="url"
			:maxlength="EXTERNAL_URL_MAX"
			placeholder="https://…"
			autofocus
			data-testid="external-post-url"
			@update:model-value="patch({ url: String($event ?? '') })"
		/>
	</FormField>
	<FormField :label="$t('admin.posts.title')">
		<Input
			:model-value="model.title"
			:maxlength="PAGE_TITLE_MAX"
			data-testid="external-post-title"
			@update:model-value="patch({ title: String($event ?? '') })"
		/>
	</FormField>
	<FormField :label="$t('admin.posts.description')">
		<Textarea
			:model-value="model.description"
			:maxlength="META_DESCRIPTION_MAX"
			:rows="3"
			data-testid="external-post-description"
			@update:model-value="patch({ description: String($event ?? '') })"
		/>
	</FormField>
</template>
