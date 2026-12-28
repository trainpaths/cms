<script setup lang="ts">
import { FormField, Input } from '@trainpaths/nb-ui'
import SettingsSection from '../../editor/SettingsSection.vue'
import type { BlockInstance } from '../../core/types'
import { useBlockAttribute } from '../../composables/useBlockAttribute'

const props = defineProps<{ block: BlockInstance }>()

const url = useBlockAttribute(() => props.block, 'url', '')
</script>

<template>
	<SettingsSection :title="$t('blocks.link.title')">
		<FormField :label="$t('editor.link.url')">
			<Input
				v-model="url"
				type="url"
				placeholder="https://..."
			/>
		</FormField>
	</SettingsSection>
</template>
