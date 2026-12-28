<script setup lang="ts">
import { computed } from 'vue'
import type { BlockInstance, PublicPostSummary } from '../../core/types'
import { safeHref } from '../../core/links'
import { usePublicPostsStore } from '../../../../stores/posts'
import { filterPosts, parseTags, postDate } from '../../../posts'
import { DEFAULT_LANGUAGE, useLanguageSwitch } from '../../../../i18n'
import MediaImage from '../../../../components/MediaImage.vue'
import { columnSizes, usePageImages } from '../../../images'

/**
 * Cards of the published posts the block's settings select (tags: any of; limit), shared by view and edit.
 * `linked` false (editor canvas): no navigation away from the editor.
 */
const props = withDefaults(defineProps<{ block: BlockInstance; linked?: boolean }>(), { linked: true })

const store = usePublicPostsStore()
const posts = computed(() =>
	filterPosts(store.posts, {
		tags: parseTags(props.block.attributes.tags),
		limit: Number(props.block.attributes.limit) || 0,
	}),
)
const languageSwitch = useLanguageSwitch()
// two columns from @md on, three from @3xl (768px)
const { contentWidth } = usePageImages()
const sizes = columnSizes(contentWidth, contentWidth && contentWidth > 768 ? 1 / 3 : 1 / 2, 496)
const linkOf = (post: PublicPostSummary) =>
	post.externalUrl
		? { href: safeHref(post.externalUrl), target: '_blank', rel: 'noopener' }
		: { to: { name: 'public-page', params: { slug: post.slug } } }
const tag = computed(() => languageSwitch?.current.value.tag ?? DEFAULT_LANGUAGE.tag)
</script>

<template>
	<div
		v-if="posts.length"
		class="grid grid-cols-1 gap-16 p-16 @md:grid-cols-2 @3xl:grid-cols-3"
		data-testid="posts"
	>
		<component
			:is="!linked ? 'div' : post.externalUrl ? 'a' : 'RouterLink'"
			v-for="post in posts"
			:key="post.slug"
			v-bind="linked ? linkOf(post) : {}"
			class="flex flex-col overflow-hidden rounded-lg bg-white text-inherit no-underline shadow-xs hover:shadow-md"
			data-testid="posts-card"
		>
			<MediaImage
				v-if="post.hero"
				:media="post.hero"
				:sizes="sizes"
				class="aspect-video w-full object-cover"
			/>
			<div class="flex flex-1 flex-col gap-6 p-16">
				<span
					v-if="post.publishedAt"
					class="text-xs text-gray-500"
					>{{ postDate(post.publishedAt, tag) }}</span
				>
				<h3 class="m-0 text-lg font-semibold text-gray-900">
					{{ post.title }}
					<span
						v-if="post.externalUrl"
						aria-hidden="true"
						>↗</span
					>
				</h3>
				<p
					v-if="post.description"
					class="m-0 line-clamp-3 text-sm text-gray-600"
				>
					{{ post.description }}
				</p>
			</div>
		</component>
	</div>
	<slot
		v-else
		name="empty"
	/>
</template>
