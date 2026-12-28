<script setup lang="ts">
import { FormField, Input } from '@trainpaths/nb-ui'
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
	<SettingsSection
		:title="$t('blocks.newsletter.title')"
		:info="$t('editor.newsletter.defaults')"
	>
		<div class="flex flex-col gap-12">
			<FormField
				v-for="{ key, standard, text } in fields"
				:key="key"
				:label="$t(`editor.newsletter.${key}`)"
			>
				<Input
					v-model="text.value.value"
					:placeholder="text.original.value || $t(standard)"
					:data-testid="`newsletter-${key}`"
				/>
			</FormField>
		</div>
	</SettingsSection>
</template>
