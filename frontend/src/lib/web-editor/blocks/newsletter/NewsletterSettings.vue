<script setup lang="ts">
import SettingsSection from '../../editor/SettingsSection.vue'
import type { BlockInstance } from '../../core/types'
import { useBlockText } from '../../composables/useBlockAttribute'

const props = defineProps<{ block: BlockInstance }>()

const fields = [
	{ key: 'title', standard: 'newsletter.form.title' },
	{ key: 'label', standard: 'newsletter.form.email' },
	{ key: 'button', standard: 'newsletter.form.submit' },
	{ key: 'success', standard: 'newsletter.form.done' },
].map((field) => ({ ...field, text: useBlockText(() => props.block, field.key) }))
</script>

<template>
	<SettingsSection :title="$t('blocks.newsletter.title')">
		<div class="flex flex-col gap-12">
			<label
				v-for="{ key, standard, text } in fields"
				:key="key"
				class="field-label"
			>
				{{ $t(`editor.newsletter.${key}`) }}
				<input
					v-model="text.value.value"
					class="input-field mt-4"
					:placeholder="text.original.value || $t(standard)"
					:data-testid="`newsletter-${key}`"
				/>
			</label>
			<p class="m-0 text-xs text-gray-500">{{ $t('editor.newsletter.defaults') }}</p>
		</div>
	</SettingsSection>
</template>
