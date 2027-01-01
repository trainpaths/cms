<script setup lang="ts">
import { ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { useAuthStore } from '../../stores/auth'
import { storeToRefs } from 'pinia'
import { Button, Input, Card, Alert, Form, Link } from '@trainpaths/nb-ui'
import CodeInput from '../../components/two-factor/CodeInput.vue'
import LanguageDropdown from '../../components/LanguageDropdown.vue'

// Staff (site owner) login. No register / forgot-password links: staff accounts are created by a
// super admin and the reset flow is customer-only.
const router = useRouter()
const authStore = useAuthStore()
const { error, loading, loginChallenge } = storeToRefs(authStore)

const email = ref('')
const password = ref('')
const code = ref('')
const recovery = ref(false)

authStore.cancelLogin()
watch(loginChallenge, () => (recovery.value = false))

async function handleSubmit() {
	if ((await authStore.loginStaff(email.value, password.value)) && !loginChallenge.value) enter()
}

async function handleCode() {
	if (await authStore.verifyLogin(code.value)) enter()
	code.value = ''
}

function enter() {
	const redirect = authStore.consumeRedirectAfterLogin()
	router.push(redirect ?? { name: 'dashboard' })
}

function toggleRecovery() {
	recovery.value = !recovery.value
	code.value = ''
	authStore.clearError()
}
</script>

<template>
	<div class="p-32 max-w-480 mx-auto font-sans">
		<Card>
			<div class="mb-24 flex items-center justify-between gap-16">
				<h1 class="m-0 text-2xl font-bold">{{ $t('admin.login.heading') }}</h1>
				<LanguageDropdown align="end" />
			</div>

			<Form
				v-if="loginChallenge"
				@submit="handleCode"
			>
				<p class="m-0">
					{{ recovery ? $t('admin.twoFactor.enterRecovery') : $t('admin.twoFactor.enterCode') }}
				</p>
				<CodeInput
					v-model="code"
					:recovery="recovery"
				/>
				<Alert
					v-if="error"
					type="error"
				>
					{{ error }}
				</Alert>
				<Button
					type="submit"
					:loading="loading"
					data-testid="login-verify"
				>
					{{ $t('admin.twoFactor.confirm') }}
				</Button>
				<Button
					variant="ghost"
					data-testid="login-recovery"
					@click="toggleRecovery"
				>
					{{ recovery ? $t('admin.twoFactor.useApp') : $t('admin.twoFactor.useRecovery') }}
				</Button>
			</Form>
			<Form
				v-else
				@submit="handleSubmit"
			>
				<Input
					v-model="email"
					type="email"
					:placeholder="$t('common.email')"
				/>
				<Input
					v-model="password"
					type="password"
					:placeholder="$t('common.password')"
				/>
				<Alert
					v-if="error"
					type="error"
				>
					{{ error }}
				</Alert>
				<Button
					type="submit"
					:disabled="loading"
					:loading="loading"
				>
					{{ loading ? $t('screens.login.submitting') : $t('screens.login.submit') }}
				</Button>
			</Form>

			<p class="mt-16 text-black opacity-60">
				<Button
					v-if="loginChallenge"
					variant="ghost"
					@click="authStore.cancelLogin()"
					>{{ $t('common.back') }}</Button
				>
				<Link
					v-else
					to="/"
					>{{ $t('common.back') }}</Link
				>
			</p>
		</Card>
	</div>
</template>
