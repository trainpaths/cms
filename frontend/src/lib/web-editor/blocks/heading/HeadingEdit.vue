<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import InlineToolbar from '../../editor/InlineToolbar.vue'
import TextField from '../../editor/TextField.vue'
import ToolbarDropdown from '../../editor/ToolbarDropdown.vue'
import type { BlockInstance } from '../../core/types'
import { useSelection } from '../../composables/useSelection'
import { useBlockAttribute, useBlockText } from '../../composables/useBlockAttribute'

const props = defineProps<{ block: BlockInstance }>()
const { t } = useI18n()
const { isSelected } = useSelection()

const selected = computed(() => isSelected(props.block.id))

const { value: text, original } = useBlockText(() => props.block, 'text')
const level = useBlockAttribute(() => props.block, 'level', 2)

const levelOptions = computed(() =>
	[1, 2, 3, 4, 5, 6].map((n) => ({ value: n, label: t('editor.heading.level', { n }) })),
)

const headingSizes: Record<number, string> = {
	1: 'text-4xl',
	2: 'text-3xl',
	3: 'text-2xl',
	4: 'text-xl',
	5: 'text-lg',
	6: 'text-base',
}
const colorClass = computed(() => (props.block.attributes.textColor ? '' : 'text-gray-900'))
</script>

<template>
	<div>
		<InlineToolbar
			:show="selected"
			:block-id="block.id"
		>
			<ToolbarDropdown
				v-model="level"
				:options="levelOptions"
				:title="$t('editor.heading.levelTitle')"
			>
				<template #default="{ value }">H{{ value }}</template>
			</ToolbarDropdown>
		</InlineToolbar>

		<TextField
			v-model="text"
			:tag="`h${level}`"
			class="m-0 p-16 font-bold"
			:class="[headingSizes[level], colorClass]"
			:placeholder="original || $t('editor.heading.placeholder')"
		/>
	</div>
</template>
