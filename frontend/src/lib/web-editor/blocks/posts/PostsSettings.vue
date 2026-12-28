<script setup lang="ts">
import { FormField, Input } from '@trainpaths/nb-ui'
import SettingsSection from '../../editor/SettingsSection.vue'
import type { BlockInstance } from '../../core/types'
import { useBlockAttribute } from '../../composables/useBlockAttribute'

const props = defineProps<{ block: BlockInstance }>()

const tags = useBlockAttribute(() => props.block, 'tags', '')
const limit = useBlockAttribute(() => props.block, 'limit', 0)
</script>

<template>
	<SettingsSection
		:title="$t('blocks.posts.title')"
		:info="$t('editor.posts.hint')"
	>
		<div class="flex flex-col gap-12">
			<FormField :label="$t('editor.posts.tags')">
				<Input
					:model-value="tags"
					:placeholder="$t('editor.posts.tagsPlaceholder')"
					data-testid="posts-tags"
					@change="tags = ($event.target as HTMLInputElement).value"
				/>
			</FormField>
			<FormField :label="$t('editor.posts.limit')">
				<Input
					:model-value="limit"
					type="number"
					min="0"
					max="100"
					data-testid="posts-limit"
					@change="
						limit = Math.max(
							0,
							Math.min(100, Math.round(Number(($event.target as HTMLInputElement).value) || 0)),
						)
					"
				/>
			</FormField>
		</div>
	</SettingsSection>
</template>
