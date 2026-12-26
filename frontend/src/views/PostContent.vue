<script setup lang="ts">
import { computed } from 'vue'
// direct imports, not the barrel: this is in the public bundle, the barrel drags in the editor
import RichTextView from '../lib/web-editor/view/RichTextView.vue'
import ViewBlockList from '../lib/web-editor/view/ViewBlockList.vue'
import { useMediaStore } from '../stores/media'
import { DEFAULT_LANGUAGE, useLanguageSwitch } from '../i18n'
import { postDate } from '../lib/posts'
import { providePageImages } from '../lib/images'
import MediaImage from '../components/MediaImage.vue'
import type { TemplatePage } from '../public/templates'

/**
 * The fixed post layout (page kind `post`): hero image, title, date and tags, then the post's rich text and its
 * blocks. Public site + admin preview; instances restyle it by overriding this file (stable override point, same props).
 */
const props = defineProps<{ page: TemplatePage }>()

const media = useMediaStore()
const hero = computed(() => (props.page.heroMediaId ? media.get(props.page.heroMediaId) : null))
// max-w-3xl; the hero, if any, is the first image
providePageImages({ contentWidth: 768, blocks: () => (hero.value ? [] : props.page.blocks) })
const languageSwitch = useLanguageSwitch()
const date = computed(() => postDate(props.page.publishedAt, languageSwitch?.current.value.tag ?? DEFAULT_LANGUAGE.tag))
const tags = computed(() => props.page.tags ?? [])
</script>

<template>
	<!-- @container like PageContent: the text blocks use container-query variants -->
	<article
		class="@container mx-auto w-full max-w-3xl px-24 py-48 font-sans"
		data-testid="post"
	>
		<MediaImage
			v-if="hero"
			:media="hero"
			sizes="(min-width: 768px) 720px, 100vw"
			priority
			class="mb-32 block max-h-480 w-full rounded-lg object-cover"
			data-testid="post-hero"
		/>
		<h1 class="m-0 text-3xl font-bold text-gray-900">{{ page.title }}</h1>
		<div
			v-if="date || tags.length"
			class="mt-12 flex flex-wrap items-center gap-8 text-sm text-gray-500"
		>
			<time
				v-if="date"
				:datetime="page.publishedAt ?? undefined"
				>{{ date }}</time
			>
			<ul
				v-if="tags.length"
				class="m-0 flex list-none flex-wrap gap-6 p-0"
				:aria-label="$t('site.postTags')"
			>
				<li
					v-for="tag in tags"
					:key="tag"
					class="rounded-full bg-gray-100 px-10 py-2 text-xs text-gray-600"
					data-testid="post-tag"
				>
					{{ tag }}
				</li>
			</ul>
		</div>
		<slot name="before" />
		<div class="mt-24 flex flex-col gap-10">
			<RichTextView :doc="page.richText" />
			<ViewBlockList :blocks="page.blocks" />
		</div>
		<slot name="after" />
	</article>
</template>
