<script setup lang="ts">
import SettingsSection from '../../editor/SettingsSection.vue'
import type { BlockInstance } from '../../core/types'
import { useBlockAttribute } from '../../composables/useBlockAttribute'

const props = defineProps<{ block: BlockInstance }>()

const tags = useBlockAttribute(() => props.block, 'tags', '')
const limit = useBlockAttribute(() => props.block, 'limit', 0)
</script>

<template>
	<SettingsSection :title="$t('blocks.posts.title')">
		<div class="flex flex-col gap-12">
			<label class="field-label">
				{{ $t('editor.posts.tags') }}
				<input
					v-model.lazy="tags"
					class="input-field mt-4"
					:placeholder="$t('editor.posts.tagsPlaceholder')"
					data-testid="posts-tags"
				/>
			</label>
			<label class="field-label">
				{{ $t('editor.posts.limit') }}
				<input
					:value="limit"
					type="number"
					min="0"
					max="100"
					class="input-field mt-4"
					data-testid="posts-limit"
					@change="
						limit = Math.max(
							0,
							Math.min(100, Math.round(Number(($event.target as HTMLInputElement).value) || 0)),
						)
					"
				/>
			</label>
			<p class="m-0 text-xs text-gray-500">{{ $t('editor.posts.hint') }}</p>
		</div>
	</SettingsSection>
</template>
