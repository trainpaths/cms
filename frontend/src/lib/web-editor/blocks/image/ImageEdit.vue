<script setup lang="ts">
import { ref, computed, watch } from 'vue'
import InlineToolbar from '../../editor/InlineToolbar.vue'
import TextField from '../../editor/TextField.vue'
import MediaActions from '../../media/MediaActions.vue'
import type { BlockInstance } from '../../core/types'
import { useSelection } from '../../composables/useSelection'
import { useBlockText } from '../../composables/useBlockAttribute'
import { useMediaImage } from '../../media/useMediaImage'
import { assignMedia } from '../../media/assignMedia'
import { useImageWidth } from './useImageWidth'
import MediaImage from '../../../../components/MediaImage.vue'

const props = defineProps<{ block: BlockInstance }>()
const { isSelected } = useSelection()

const selected = computed(() => isSelected(props.block.id))

const { asset, src, alt, missing } = useMediaImage(() => props.block)
const { value: caption, original: originalCaption } = useBlockText(() => props.block, 'caption')
const width = useImageWidth(() => props.block)

const imgError = ref(false)

watch(src, () => {
	imgError.value = false
})

function choose(mediaId: string) {
	assignMedia(props.block.id, mediaId)
}
</script>

<template>
	<div class="p-16">
		<InlineToolbar
			:show="selected"
			:block-id="block.id"
		>
			<!-- media actions: placeholder below, replace in the settings sidebar -->
			<div class="flex items-center gap-4">
				<span class="text-xs text-gray-400">{{ $t('editor.image.widthShort') }}:</span>
				<!-- own keys: written on blur, Ctrl+Z before that is the input's -->
				<input
					data-own-keys
					:value="width"
					type="number"
					min="1"
					max="100"
					class="toolbar-input w-48"
					:aria-label="$t('editor.width.title')"
					@change="width = Number(($event.target as HTMLInputElement).value)"
				/>
				<span class="text-xs text-gray-400">%</span>
			</div>
		</InlineToolbar>

		<figure class="m-0">
			<template v-if="src">
				<MediaImage
					v-if="!imgError"
					:media="asset"
					:alt="alt"
					eager
					:style="{ width: `${width}%` }"
					class="mx-auto block rounded"
					@error="imgError = true"
				/>
				<div
					v-else
					class="rounded bg-gray-100 px-16 py-32 text-center text-sm text-gray-400"
				>
					{{ $t('editor.image.failed') }}
				</div>
			</template>
			<div
				v-else
				class="flex flex-col items-center gap-8 rounded border-2 border-dashed border-gray-200 bg-gray-50 py-32 text-gray-400"
			>
				<span class="text-3xl">🖼</span>
				<span class="text-sm">
					{{ missing ? $t('editor.image.deleted') : $t('editor.image.add') }}
				</span>
				<MediaActions @select="choose($event.id)" />
			</div>
			<TextField
				v-model="caption"
				tag="figcaption"
				class="mt-8 text-center text-sm text-gray-500"
				:placeholder="originalCaption || $t('editor.image.caption')"
			/>
		</figure>
	</div>
</template>
