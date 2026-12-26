<script setup lang="ts">
import { computed } from 'vue'
import MediaActions from '../media/MediaActions.vue'
import MediaImage from '../../../components/MediaImage.vue'
import { useEditorStore } from '../../../stores/editor'
import { useMediaStore } from '../../../stores/media'

/**
 * A post's hero image above its text on the canvas (the post layout's place for it): choose, replace or remove.
 * Saved with the content (store.setHeroMedia).
 */
const store = useEditorStore()
const media = useMediaStore()
const hero = computed(() => (store.pageHeroMediaId ? media.get(store.pageHeroMediaId) : null))
const missing = computed(() => !!store.pageHeroMediaId && !hero.value)
</script>

<template>
	<div
		class="font-cms mx-auto w-full max-w-3xl px-16 pt-16"
		data-testid="post-hero-edit"
	>
		<div
			v-if="hero"
			class="group relative"
		>
			<MediaImage
				:media="hero"
				sizes="(min-width: 768px) 736px, 100vw"
				eager
				class="block max-h-480 w-full rounded-lg object-cover"
				data-testid="post-hero-image"
			/>
			<div class="absolute left-8 top-8 flex items-center gap-8 rounded-md bg-gray-900 px-8 py-6 shadow-lg">
				<MediaActions
					dark
					replace
					@select="store.setHeroMedia($event.id)"
				/>
				<button
					type="button"
					class="cursor-pointer border-none bg-transparent p-0 text-xs text-white/80 hover:text-white"
					data-testid="post-hero-remove"
					@click="store.setHeroMedia(null)"
				>
					{{ $t('editor.post.removeHero') }}
				</button>
			</div>
		</div>
		<div
			v-else
			class="flex flex-col items-center gap-8 rounded-lg border-2 border-dashed border-gray-200 bg-gray-50 py-32 text-gray-400"
		>
			<span class="text-sm">{{ missing ? $t('editor.image.deleted') : $t('editor.post.addHero') }}</span>
			<MediaActions @select="store.setHeroMedia($event.id)" />
		</div>
	</div>
</template>
