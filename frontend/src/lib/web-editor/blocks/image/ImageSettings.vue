<script setup lang="ts">
import { Input } from '@trainpaths/nb-ui'
import SettingsSection from '../../editor/SettingsSection.vue'
import MediaField from '../../media/MediaField.vue'
import type { BlockInstance } from '../../core/types'
import { useImageWidth } from './useImageWidth'

const props = defineProps<{ block: BlockInstance }>()

const width = useImageWidth(() => props.block)
</script>

<template>
	<SettingsSection :title="$t('blocks.image.title')">
		<div class="flex flex-col gap-12">
			<MediaField :block="block" />
			<div class="flex flex-col gap-4">
				<span class="text-sm font-medium text-black">{{ $t('editor.image.widthPercent') }}</span>
				<div class="flex items-center gap-8">
					<!-- commit on release: every input step would be an undo entry + autosave tick -->
					<input
						:value="width"
						type="range"
						min="1"
						max="100"
						class="flex-1 accent-primary"
						:aria-label="$t('editor.image.widthSlider')"
						@change="width = Number(($event.target as HTMLInputElement).value)"
					/>
					<!-- own keys: written on blur, Ctrl+Z before that is the input's -->
					<Input
						data-own-keys
						:model-value="width"
						type="number"
						min="1"
						max="100"
						class="w-72! shrink-0"
						:aria-label="$t('editor.width.title')"
						@change="width = Number(($event.target as HTMLInputElement).value)"
					/>
				</div>
			</div>
		</div>
	</SettingsSection>
</template>
