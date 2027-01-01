<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Alert, Badge, Button, Card, Loading, useConfirm, useToast } from '@trainpaths/nb-ui'
import { deleteApiStaffById, deleteApiStaffById2Fa, getApiStaff, putApiStaffById } from '../../api/sdk.gen'
import type { StaffUser } from '../../api/types.gen'
import { errorMessage } from '../../api-error'
import { useFormat } from '../../i18n'
import { useAuthStore } from '../../stores/auth'
import type { ActionItem } from '../ActionMenu.vue'
import PasswordDialog from './PasswordDialog.vue'
import StaffDialog from './StaffDialog.vue'
import UserRow from './UserRow.vue'

/** Admin accounts (super admins only): create, edit, temporary password, block, delete. */

const { t } = useI18n()
const format = useFormat()
const auth = useAuthStore()
const { confirm } = useConfirm()
const { toast } = useToast()

const users = ref<StaffUser[] | null>(null)
const error = ref<string | null>(null)
/** open dialog: `create`, or an action on `user` */
const dialog = ref<{ type: 'create' } | { type: 'edit' | 'password'; user: StaffUser } | null>(null)

const isSelf = (user: StaffUser) => user.id === auth.user?.id
const nameOf = (user: StaffUser) => user.displayName || user.email

onMounted(load)

async function load() {
	try {
		users.value = (await getApiStaff()).data
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.users.loadFailed'))
	}
}

async function saved(message: string) {
	const current = dialog.value
	dialog.value = null
	toast({ message, type: 'success' })
	// the own name or email shows elsewhere too
	if (current?.type === 'edit' && isSelf(current.user)) await auth.fetchCurrentUser()
	await load()
}

async function setActive(user: StaffUser, isActive: boolean) {
	if (!isActive) {
		const ok = await confirm({
			title: t('admin.users.blockTitle', { name: nameOf(user) }),
			message: t('admin.users.blockHint'),
			confirmText: t('admin.users.block'),
			cancelText: t('common.cancel'),
			danger: true,
		})
		if (!ok) return
	}
	error.value = null
	try {
		await putApiStaffById({ path: { id: user.id }, body: { isActive } })
		await load()
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.users.saveFailed'))
	}
}

async function remove(user: StaffUser) {
	const ok = await confirm({
		title: t('admin.users.deleteTitle', { name: nameOf(user) }),
		message: t('admin.users.deleteAdminHint'),
		confirmText: t('common.delete'),
		cancelText: t('common.cancel'),
		danger: true,
	})
	if (!ok) return
	error.value = null
	try {
		await deleteApiStaffById({ path: { id: user.id } })
		await load()
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.users.deleteFailed'))
	}
}

async function resetTwoFactor(user: StaffUser) {
	const ok = await confirm({
		title: t('admin.twoFactor.resetTitle', { name: nameOf(user) }),
		message: t('admin.twoFactor.resetHint'),
		confirmText: t('admin.twoFactor.reset'),
		cancelText: t('common.cancel'),
		danger: true,
	})
	if (!ok) return
	error.value = null
	try {
		await deleteApiStaffById2Fa({ path: { id: user.id } })
		await load()
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.users.saveFailed'))
	}
}

function actions(user: StaffUser): ActionItem[] {
	// the API refuses these on the own account (no lock-out)
	const own = isSelf(user) ? { disabled: true, title: t('admin.users.ownAccount') } : {}
	const reset: ActionItem = {
		label: t('admin.twoFactor.reset'),
		icon: 'smartphone',
		testId: 'user-reset-2fa',
		onSelect: () => resetTwoFactor(user),
		...own,
	}
	return [
		{
			label: t('common.edit'),
			icon: 'edit',
			testId: 'user-edit',
			onSelect: () => (dialog.value = { type: 'edit', user }),
		},
		{
			label: t('admin.users.setPassword'),
			icon: 'settings',
			testId: 'user-set-password',
			onSelect: () => (dialog.value = { type: 'password', user }),
			...own,
		},
		...(user.twoFactorEnabled ? [reset] : []),
		user.isActive
			? {
					label: t('admin.users.block'),
					icon: 'x',
					testId: 'user-block',
					onSelect: () => setActive(user, false),
					...own,
				}
			: {
					label: t('admin.users.unblock'),
					icon: 'check',
					testId: 'user-unblock',
					onSelect: () => setActive(user, true),
				},
		{
			label: t('common.delete'),
			icon: 'trash',
			danger: true,
			testId: 'user-delete',
			onSelect: () => remove(user),
			...own,
		},
	]
}

function details(user: StaffUser): string[] {
	return [
		user.lastLoginAt
			? t('admin.users.lastLogin', { date: format.dateTime(user.lastLoginAt) })
			: t('admin.users.neverLoggedIn'),
	]
}
</script>

<template>
	<Card
		:title="$t('admin.users.admins')"
		data-testid="staff-list"
	>
		<Alert
			v-if="error"
			type="error"
			dismissible
			class="mb-12"
			@dismiss="error = null"
		>
			{{ error }}
		</Alert>
		<Loading
			v-if="!users && !error"
			:label="$t('common.loading')"
		/>
		<template v-if="users">
			<Button
				bg="primary"
				class="mb-12"
				data-testid="staff-new"
				@click="dialog = { type: 'create' }"
			>
				{{ $t('admin.users.new') }}
			</Button>
			<ul class="m-0 flex list-none flex-col divide-y divide-gray-200 p-0">
				<UserRow
					v-for="user in users"
					:key="user.id"
					:name="user.displayName"
					:email="user.email"
					:details="details(user)"
					:actions="actions(user)"
					:blocked="!user.isActive"
					data-testid="staff-row"
				>
					<Badge
						size="sm"
						:color="user.isSuperAdmin ? 'primary' : 'accent'"
						>{{ user.isSuperAdmin ? $t('admin.users.superAdmin') : $t('admin.users.admin') }}</Badge
					>
					<Badge
						v-if="isSelf(user)"
						size="sm"
						variant="outline"
						>{{ $t('admin.users.you') }}</Badge
					>
					<Badge
						v-if="!user.isActive"
						size="sm"
						color="danger"
						>{{ $t('admin.users.blocked') }}</Badge
					>
					<Badge
						v-if="user.mustChangePassword"
						size="sm"
						color="warning"
						>{{ $t('admin.users.temporaryPassword') }}</Badge
					>
					<Badge
						v-if="!user.twoFactorEnabled"
						size="sm"
						color="warning"
						>{{ $t('admin.twoFactor.missing') }}</Badge
					>
				</UserRow>
			</ul>
		</template>

		<StaffDialog
			v-if="dialog?.type === 'create' || dialog?.type === 'edit'"
			:user="dialog.type === 'edit' ? dialog.user : undefined"
			:self="dialog.type === 'edit' && isSelf(dialog.user)"
			@close="dialog = null"
			@saved="saved(dialog.type === 'edit' ? $t('admin.users.saved') : $t('admin.users.created'))"
		/>
		<PasswordDialog
			v-if="dialog?.type === 'password'"
			:user="dialog.user"
			@close="dialog = null"
			@saved="saved($t('admin.users.passwordSet'))"
		/>
	</Card>
</template>
