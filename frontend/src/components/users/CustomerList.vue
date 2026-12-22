<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Alert, Badge, Card, EmptyState, Icon, Input, Loading, Pagination, useConfirm } from '@trainpaths/nb-ui'
import { deleteApiCustomersById, getApiCustomers, putApiCustomersById } from '../../api/sdk.gen'
import type { CustomerUser } from '../../api/types.gen'
import { errorMessage } from '../../api-error'
import { useFormat } from '../../i18n'
import type { ActionItem } from '../ActionMenu.vue'
import UserRow from './UserRow.vue'

/** Customer logins of the public site: search, block; `canDelete` (super admins): delete. */
const props = defineProps<{ canDelete: boolean }>()

const PAGE_SIZE = 20

const { t } = useI18n()
const format = useFormat()
const { confirm } = useConfirm()

const customers = ref<CustomerUser[] | null>(null)
const total = ref(0)
const page = ref(1)
const search = ref('')
const error = ref<string | null>(null)

const nameOf = (customer: CustomerUser) => customer.displayName || customer.email

let latest = 0
async function load() {
	const request = ++latest
	try {
		const { data } = await getApiCustomers({
			query: { search: search.value.trim() || undefined, page: page.value, pageSize: PAGE_SIZE },
		})
		// a slower, older answer must not replace a newer one
		if (request !== latest) return
		// last row of the last page deleted
		const pages = Math.max(1, Math.ceil(data.total / PAGE_SIZE))
		if (page.value > pages) {
			page.value = pages
			return load()
		}
		customers.value = data.items
		total.value = data.total
		error.value = null
	} catch (err: unknown) {
		if (request === latest) error.value = errorMessage(err, t('admin.users.loadFailed'))
	}
}

onMounted(load)

function goTo(target: number) {
	page.value = target
	load()
}

let timer: ReturnType<typeof setTimeout> | undefined
watch(search, () => {
	clearTimeout(timer)
	timer = setTimeout(() => goTo(1), 250)
})
onBeforeUnmount(() => clearTimeout(timer))

async function setActive(customer: CustomerUser, isActive: boolean) {
	if (!isActive) {
		const ok = await confirm({
			title: t('admin.users.blockTitle', { name: nameOf(customer) }),
			message: t('admin.users.blockHint'),
			confirmText: t('admin.users.block'),
			cancelText: t('common.cancel'),
			danger: true,
		})
		if (!ok) return
	}
	error.value = null
	try {
		await putApiCustomersById({ path: { id: customer.id }, body: { isActive } })
		await load()
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.users.saveFailed'))
	}
}

async function remove(customer: CustomerUser) {
	const ok = await confirm({
		title: t('admin.users.deleteTitle', { name: nameOf(customer) }),
		message: t('common.cannotUndo'),
		confirmText: t('common.delete'),
		cancelText: t('common.cancel'),
		danger: true,
	})
	if (!ok) return
	error.value = null
	try {
		await deleteApiCustomersById({ path: { id: customer.id } })
		await load()
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.users.deleteFailed'))
	}
}

function actions(customer: CustomerUser): ActionItem[] {
	const items: ActionItem[] = [
		customer.isActive
			? {
					label: t('admin.users.block'),
					icon: 'x',
					testId: 'user-block',
					onSelect: () => setActive(customer, false),
				}
			: {
					label: t('admin.users.unblock'),
					icon: 'check',
					testId: 'user-unblock',
					onSelect: () => setActive(customer, true),
				},
	]
	if (props.canDelete)
		items.push({
			label: t('common.delete'),
			icon: 'trash',
			danger: true,
			testId: 'user-delete',
			onSelect: () => remove(customer),
		})
	return items
}

function details(customer: CustomerUser): string[] {
	return [
		t('admin.users.registered', { date: format.date(customer.createdAt) }),
		// none yet: registering signs in without counting as a login
		customer.lastLoginAt ? t('admin.users.lastLogin', { date: format.dateTime(customer.lastLoginAt) }) : '',
	]
}
</script>

<template>
	<Card
		:title="$t('admin.users.customers')"
		data-testid="customer-list"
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
			v-if="!customers && !error"
			:label="$t('common.loading')"
		/>
		<template v-if="customers">
			<Input
				v-model="search"
				type="search"
				class="mb-12"
				maxlength="256"
				:placeholder="$t('admin.users.search')"
				:aria-label="$t('admin.users.search')"
				data-testid="customer-search"
			>
				<template #prefix><Icon name="search" /></template>
			</Input>
			<EmptyState
				v-if="!customers.length"
				:title="search ? $t('admin.users.noMatch') : $t('admin.users.noCustomers')"
			/>
			<ul
				v-else
				class="m-0 flex list-none flex-col divide-y divide-gray-200 p-0"
			>
				<UserRow
					v-for="customer in customers"
					:key="customer.id"
					:name="customer.displayName"
					:email="customer.email"
					:details="details(customer)"
					:actions="actions(customer)"
					:blocked="!customer.isActive"
					data-testid="customer-row"
				>
					<Badge
						v-if="!customer.isActive"
						size="sm"
						color="danger"
						>{{ $t('admin.users.blocked') }}</Badge
					>
					<Badge
						v-if="!customer.isEmailConfirmed"
						size="sm"
						variant="outline"
						>{{ $t('admin.users.unconfirmed') }}</Badge
					>
				</UserRow>
			</ul>
			<Pagination
				v-if="total > PAGE_SIZE"
				class="mt-12"
				:page="page"
				:total="total"
				:page-size="PAGE_SIZE"
				@update:page="goTo"
			/>
		</template>
	</Card>
</template>
