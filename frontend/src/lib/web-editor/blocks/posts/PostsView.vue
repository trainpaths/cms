<script setup lang="ts">
import { onMounted } from 'vue'
import type { BlockInstance } from '../../core/types'
import { usePublicPostsStore } from '../../../../stores/posts'
import PostsList from './PostsList.vue'

defineProps<{ block: BlockInstance }>()

// the public app is seeded with the posts; the admin preview loads them
const store = usePublicPostsStore()
onMounted(() => void store.ensure())
</script>

<template>
	<PostsList :block="block" />
</template>
