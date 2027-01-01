<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useI18n } from 'vue-i18n'
import { Alert, Button, Card, Form, Link, Loading } from '@trainpaths/nb-ui'
import { postApiAuthStaff2FaSetup } from '../api/sdk.gen'
import type { TwoFactorSetup } from '../api/types.gen'
import { errorMessage } from '../api-error'
import { useAuthStore } from '../stores/auth'
import CodeInput from '../components/two-factor/CodeInput.vue'
import QrCode from '../components/two-factor/QrCode.vue'
import RecoveryCodes from '../components/two-factor/RecoveryCodes.vue'

/** Connects an authenticator app: forced at the first login, later from Profile for a new phone. */
const router = useRouter()
const auth = useAuthStore()
const { t } = useI18n()
const { error, loading } = storeToRefs(auth)

// kept: the confirmed session no longer says so
const required = !!auth.user?.twoFactorSetupRequired
const setup = ref<TwoFactorSetup | null>(null)
const setupError = ref<string | null>(null)
const code = ref('')
const recoveryCodes = ref<string[] | null>(null)

auth.clearError()
onMounted(start)

async function start() {
	setupError.value = null
	try {
		setup.value = (await postApiAuthStaff2FaSetup()).data
	} catch (err: unknown) {
		setupError.value = errorMessage(err, t('admin.twoFactor.failed'))
	}
}

async function confirm() {
	recoveryCodes.value = await auth.enableTwoFactor(code.value)
	code.value = ''
}

async function logout() {
	await auth.logout()
	router.push({ name: 'admin-login' })
}

const grouped = (secret: string) => secret.replace(/(.{4})(?=.)/g, '$1 ')
</script>

<template>
	<div class="mx-auto max-w-480 p-32 font-sans">
		<Card>
			<div class="mb-24 flex items-center justify-between gap-16">
				<h1 class="m-0 text-2xl font-bold">
					{{ recoveryCodes ? $t('admin.twoFactor.recoveryCodes') : $t('admin.twoFactor.title') }}
				</h1>
				<template v-if="!recoveryCodes">
					<Button
						v-if="required"
						variant="ghost"
						text="secondary"
						@click="logout"
					>
						{{ $t('common.logOut') }}
					</Button>
					<Link
						v-else
						to="/admin/profile"
						>{{ $t('account.backToProfile') }}</Link
					>
				</template>
			</div>

			<template v-if="recoveryCodes">
				<RecoveryCodes :codes="recoveryCodes" />
				<Button
					class="mt-24"
					data-testid="recovery-done"
					@click="router.push({ name: required ? 'dashboard' : 'profile' })"
				>
					{{ $t('admin.twoFactor.saved') }}
				</Button>
			</template>

			<template v-else-if="setup">
				<Alert
					type="info"
					class="mb-16"
					data-testid="two-factor-setup"
				>
					{{ required ? $t('admin.twoFactor.requiredHint') : $t('admin.twoFactor.newPhoneHint') }}
				</Alert>
				<p>{{ $t('admin.twoFactor.scan') }}</p>
				<QrCode
					:text="setup.uri"
					:label="$t('admin.twoFactor.qrCode')"
					class="mx-auto my-16 block w-220"
				/>
				<p class="mb-4">{{ $t('admin.twoFactor.typeKey') }}</p>
				<p
					class="mt-0 mb-24 font-mono text-sm break-words"
					data-testid="two-factor-secret"
				>
					{{ grouped(setup.secret) }}
				</p>
				<Form @submit="confirm">
					<CodeInput v-model="code" />
					<Alert
						v-if="error"
						type="error"
					>
						{{ error }}
					</Alert>
					<Button
						type="submit"
						:loading="loading"
						data-testid="two-factor-enable"
					>
						{{ $t('admin.twoFactor.turnOn') }}
					</Button>
				</Form>
			</template>

			<template v-else-if="setupError">
				<Alert
					type="error"
					class="mb-16"
				>
					{{ setupError }}
				</Alert>
				<Button @click="start">{{ $t('admin.twoFactor.retry') }}</Button>
			</template>
			<Loading
				v-else
				:label="$t('common.loading')"
			/>
		</Card>
	</div>
</template>
