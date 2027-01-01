<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Alert, Button, Card, Link, Modal, useConfirm } from '@trainpaths/nb-ui'
import { getApiAuthStaff2Fa, postApiAuthStaff2FaRecoveryCodes } from '../../api/sdk.gen'
import type { TwoFactorStatus } from '../../api/types.gen'
import { errorMessage } from '../../api-error'
import { useFormat } from '../../i18n'
import RecoveryCodes from './RecoveryCodes.vue'

/** Profile: the own two-factor login (new phone, new recovery codes). It can't be turned off. */
const { t } = useI18n()
const format = useFormat()
const { confirm } = useConfirm()

const status = ref<TwoFactorStatus | null>(null)
const codes = ref<string[] | null>(null)
const busy = ref(false)
const error = ref<string | null>(null)

onMounted(load)

async function load() {
	try {
		status.value = (await getApiAuthStaff2Fa()).data
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.twoFactor.failed'))
	}
}

async function newCodes() {
	const ok = await confirm({
		title: t('admin.twoFactor.newCodesTitle'),
		message: t('admin.twoFactor.newCodesHint'),
		confirmText: t('admin.twoFactor.newCodes'),
		cancelText: t('common.cancel'),
	})
	if (!ok) return
	busy.value = true
	error.value = null
	try {
		codes.value = (await postApiAuthStaff2FaRecoveryCodes()).data.recoveryCodes
		await load()
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.twoFactor.failed'))
	} finally {
		busy.value = false
	}
}
</script>

<template>
	<Card
		:title="$t('admin.twoFactor.title')"
		class="mt-24"
		data-testid="two-factor-card"
	>
		<Alert
			v-if="error"
			type="error"
			class="mb-12"
		>
			{{ error }}
		</Alert>
		<template v-if="status">
			<p class="mt-0 mb-4">{{ $t('admin.twoFactor.onSince', { date: format.dateTime(status.enabledAt) }) }}</p>
			<p
				class="m-0"
				:class="{ 'font-semibold text-danger': status.recoveryCodesLeft < 3 }"
				data-testid="recovery-left"
			>
				{{ $t('admin.twoFactor.codesLeft', status.recoveryCodesLeft) }}
			</p>
		</template>
		<div class="mt-16 flex flex-wrap items-center gap-16">
			<Link to="/admin/two-factor">{{ $t('admin.twoFactor.newPhone') }}</Link>
			<Button
				variant="outline"
				text="primary"
				:loading="busy"
				data-testid="recovery-new"
				@click="newCodes"
			>
				{{ $t('admin.twoFactor.newCodes') }}
			</Button>
		</div>

		<!-- persistent: closed by mistake, the codes would be gone -->
		<Modal
			:open="!!codes"
			:title="$t('admin.twoFactor.recoveryCodes')"
			persistent
			hide-close
		>
			<RecoveryCodes
				v-if="codes"
				:codes="codes"
			/>
			<template #footer>
				<Button
					data-testid="recovery-done"
					@click="codes = null"
					>{{ $t('admin.twoFactor.saved') }}</Button
				>
			</template>
		</Modal>
	</Card>
</template>
