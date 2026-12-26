<script setup lang="ts">
import { computed } from 'vue'
import type { BlockInstance } from '../../core/types'
import { useMediaImage } from '../../media/useMediaImage'
import { widthPercent } from './width'
import MediaImage from '../../../../components/MediaImage.vue'
import { columnSizes, usePageImages } from '../../../images'

const props = defineProps<{ block: BlockInstance }>()

const { asset, alt, priority } = useMediaImage(() => props.block)
const caption = computed(() => (props.block.attributes.caption as string) || '')
const percent = computed(() => widthPercent(props.block.attributes.width))
const { contentWidth } = usePageImages()
const sizes = computed(() => columnSizes(contentWidth, percent.value / 100))
</script>

<template>
	<figure
		v-if="asset"
		class="m-0 p-16"
	>
		<MediaImage
			:media="asset"
			:alt="alt"
			:sizes="sizes"
			:priority="priority"
			:style="{ width: `${percent}%` }"
			class="mx-auto block rounded"
		/>
		<figcaption
			v-if="caption"
			class="mt-8 text-center text-sm text-gray-500"
		>
			{{ caption }}
		</figcaption>
	</figure>
</template>
