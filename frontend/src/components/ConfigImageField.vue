<script setup lang="ts">
import { InfoTip } from '@trainpaths/nb-ui'
import { MediaActions, type MediaRef } from '../lib/web-editor'
import { toMediaRef } from '../lib/images'
import MediaImage from './MediaImage.vue'

/** Logo / icon slot on the configuration page: preview, Upload / Choose existing (media library), Remove. */
defineProps<{ title: string; hint: string; testId: string }>()
const model = defineModel<MediaRef | null>({ required: true })
const emit = defineEmits<{ error: [message: string] }>()
</script>

<template>
	<section
		class="flex flex-col gap-12 rounded-lg border border-gray-200 bg-white p-16 shadow-xs"
		:data-testid="testId"
	>
		<div class="flex items-center gap-6">
			<h2 class="m-0 text-base font-semibold text-gray-900">{{ title }}</h2>
			<InfoTip :text="hint" />
		</div>
		<div
			class="flex h-120 items-center justify-center rounded border border-dashed border-gray-300 bg-gray-50 p-12"
		>
			<MediaImage
				v-if="model"
				:media="model"
				:fit="[400, 96]"
				class="max-h-full max-w-full object-contain"
				:data-testid="`${testId}-preview`"
			/>
			<span
				v-else
				class="text-xs text-gray-400"
				>{{ $t('admin.config.noneSelected') }}</span
			>
		</div>
		<div class="flex items-center justify-between gap-8">
			<MediaActions
				:replace="!!model"
				:on-error="(message: string) => emit('error', message)"
				@select="model = toMediaRef($event)"
			/>
			<button
				v-if="model"
				type="button"
				class="cursor-pointer border-none bg-transparent p-0 text-xs text-red-600 hover:underline"
				:data-testid="`${testId}-remove`"
				@click="model = null"
			>
				{{ $t('admin.remove') }}
			</button>
		</div>
	</section>
</template>
