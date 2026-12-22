<script setup lang="ts">
import { computed, ref } from 'vue'
import { Alert, Button, FormField, Input, Modal, Select } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import { postApiAuthStaffRegister, putApiStaffById } from '../../api/sdk.gen'
import type { StaffUser } from '../../api/types.gen'
import { errorMessage } from '../../api-error'
import TemporaryPasswordField from './TemporaryPasswordField.vue'

/** Creates an admin (no `user`; with a temporary password) or edits one. `self`: the own role can't be changed. */
const props = defineProps<{ user?: StaffUser; self?: boolean }>()
const emit = defineEmits<{ close: []; saved: [] }>()

const { t } = useI18n()
const email = ref(props.user?.email ?? '')
const displayName = ref(props.user?.displayName ?? '')
const role = ref<'staff' | 'super_admin'>(props.user?.isSuperAdmin ? 'super_admin' : 'staff')
const password = ref('')
const saving = ref(false)
const error = ref<string | null>(null)

const roles = computed(() => [
	{ value: 'staff', label: t('admin.users.admin') },
	{ value: 'super_admin', label: t('admin.users.superAdmin') },
])

async function save() {
	if (saving.value) return
	saving.value = true
	error.value = null
	try {
		if (props.user) {
			await putApiStaffById({
				path: { id: props.user.id },
				body: {
					email: email.value,
					displayName: displayName.value,
					isSuperAdmin: role.value === 'super_admin',
				},
			})
		} else {
			await postApiAuthStaffRegister({
				body: {
					email: email.value,
					displayName: displayName.value.trim() || null,
					password: password.value,
					roles: [role.value],
				},
			})
		}
		emit('saved')
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.users.saveFailed'))
	} finally {
		saving.value = false
	}
}
</script>

<template>
	<!-- mounted with v-if by the list: always open; submit button sits in the footer, outside the form -->
	<Modal
		:open="true"
		:title="user ? $t('admin.users.editTitle') : $t('admin.users.newTitle')"
		:persistent="saving"
		data-testid="staff-dialog"
		@close="emit('close')"
	>
		<form
			id="staff-form"
			class="flex flex-col gap-16"
			@submit.prevent="save"
		>
			<FormField :label="$t('common.email')">
				<Input
					v-model="email"
					type="email"
					required
					maxlength="256"
					autocomplete="off"
					autofocus
					data-testid="staff-email"
				/>
			</FormField>
			<FormField :label="$t('account.displayName')">
				<Input
					v-model="displayName"
					maxlength="128"
					autocomplete="off"
					data-testid="staff-name"
				/>
			</FormField>
			<FormField
				:label="$t('admin.users.role')"
				:hint="self ? $t('admin.users.ownAccount') : $t('admin.users.roleHint')"
			>
				<Select
					v-model="role"
					:options="roles"
					:disabled="self"
					data-testid="staff-role"
				/>
			</FormField>
			<TemporaryPasswordField
				v-if="!user"
				v-model="password"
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
				form="staff-form"
				:loading="saving"
				data-testid="staff-save"
			>
				{{ user ? $t('common.save') : $t('admin.users.create') }}
			</Button>
		</template>
	</Modal>
</template>
