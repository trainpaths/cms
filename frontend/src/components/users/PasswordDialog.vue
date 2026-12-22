<script setup lang="ts">
import { ref } from 'vue'
import { Alert, Button, Modal } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import { postApiStaffByIdPassword } from '../../api/sdk.gen'
import type { StaffUser } from '../../api/types.gen'
import { errorMessage } from '../../api-error'
import TemporaryPasswordField from './TemporaryPasswordField.vue'

/** Gives another admin a new temporary password (forgotten password: admins have no reset email). */
const props = defineProps<{ user: StaffUser }>()
const emit = defineEmits<{ close: []; saved: [] }>()

const { t } = useI18n()
const password = ref('')
const saving = ref(false)
const error = ref<string | null>(null)

async function save() {
	if (saving.value) return
	saving.value = true
	error.value = null
	try {
		await postApiStaffByIdPassword({ path: { id: props.user.id }, body: { password: password.value } })
		emit('saved')
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.users.saveFailed'))
	} finally {
		saving.value = false
	}
}
</script>

<template>
	<Modal
		:open="true"
		:title="$t('admin.users.setPassword')"
		:persistent="saving"
		data-testid="password-dialog"
		@close="emit('close')"
	>
		<form
			id="staff-password-form"
			class="flex flex-col gap-16"
			@submit.prevent="save"
		>
			<p class="m-0">{{ $t('admin.users.setPasswordFor', { name: user.displayName || user.email }) }}</p>
			<TemporaryPasswordField
				v-model="password"
				autofocus
			/>
			<Alert
				v-if="error"
				type="error"
			>
				{{ error }}
			</Alert>
		</form>
		<template #footer>
			<Button
				variant="outline"
				:disabled="saving"
				@click="emit('close')"
			>
				{{ $t('common.cancel') }}
			</Button>
			<Button
				type="submit"
				form="staff-password-form"
				:loading="saving"
				data-testid="password-save"
			>
				{{ $t('admin.users.setPassword') }}
			</Button>
		</template>
	</Modal>
</template>
