<script setup lang="ts">
import { Alert, CloseButton } from '@trainpaths/nb-ui'

/** A failed action on an admin screen, until dismissed. `floating`: over the page (on white: Alert's tint is see-through), else in its place in the layout. */
defineProps<{ message: string | null; floating?: boolean }>()
defineEmits<{ dismiss: [] }>()
</script>

<template>
	<div
		v-if="message"
		:class="floating ? 'fixed top-16 left-1/2 z-50 -translate-x-1/2 rounded-md bg-white shadow-lg' : 'mb-16'"
	>
		<!-- not Alert's own dismiss button: its label is English only -->
		<Alert type="error">
			<div class="flex items-start justify-between gap-12">
				<span>{{ message }}</span>
				<CloseButton
					:label="$t('admin.dismiss')"
					@click="$emit('dismiss')"
				/>
			</div>
		</Alert>
	</div>
</template>
