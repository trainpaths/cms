<script setup lang="ts">
import { onMounted } from 'vue'
import type { BlockInstance } from '../../core/types'
import { usePublicPostsStore } from '../../../../stores/posts'
import PostsList from './PostsList.vue'

/** Same cards as the public view (published posts only: a draft shows up once it is published). */
defineProps<{ block: BlockInstance }>()

const store = usePublicPostsStore()
onMounted(() => void store.ensure())
</script>

<template>
	<PostsList
		:block="block"
		:linked="false"
	>
		<template #empty>
			<div
				class="m-16 rounded border-2 border-dashed border-gray-200 bg-gray-50 px-16 py-32 text-center text-sm text-gray-400"
			>
				{{ $t(store.loaded ? 'editor.posts.empty' : 'editor.posts.loading') }}
			</div>
		</template>
	</PostsList>
</template>
