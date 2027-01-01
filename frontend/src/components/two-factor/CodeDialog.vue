<script setup lang="ts">
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Alert, Button, Modal } from '@trainpaths/nb-ui'
import { errorMessage } from '../../api-error'
import { useCodePrompt } from '../../lib/freshCode'
import { useAuthStore } from '../../stores/auth'
import CodeInput from './CodeInput.vue'

/** Asks for a 2FA code before a critical action (`askForCode`). Mounted once, in `App.vue`. */
const { open, finish } = useCodePrompt()
const auth = useAuthStore()
const { t } = useI18n()
const code = ref('')
const recovery = ref(false)
// own state: the store's `loading` may belong to the action that waits for this dialog
const loading = ref(false)
const error = ref<string | null>(null)

watch(open, () => {
	recovery.value = false
	reset()
})

function reset() {
	code.value = ''
	error.value = null
}

function toggleRecovery() {
	recovery.value = !recovery.value
	reset()
}

async function submit() {
	if (loading.value) return
	loading.value = true
	error.value = null
	try {
		await auth.confirmCode(code.value)
		finish(true)
	} catch (err: unknown) {
		error.value = errorMessage(err, t('admin.twoFactor.failed'))
		code.value = ''
		// session over: the login screen comes up
		if (!auth.isAuthenticated) finish(false)
	} finally {
		loading.value = false
	}
}
</script>

<template>
	<!-- v-if: mounted only now, it lands on top of the dialog whose action asks for the code -->
	<Modal
		v-if="open"
		:open="true"
		size="sm"
		:title="$t('admin.twoFactor.confirmTitle')"
		:persistent="loading"
		data-testid="code-dialog"
		@close="finish(false)"
	>
		<form
			id="code-form"
			class="flex flex-col gap-16"
			@submit.prevent="submit"
		>
			<p class="m-0">{{ $t('admin.twoFactor.confirmHint') }}</p>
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
				variant="ghost"
				class="self-start"
				:disabled="loading"
				data-testid="code-recovery"
				@click="toggleRecovery"
			>
				{{ recovery ? $t('admin.twoFactor.useApp') : $t('admin.twoFactor.useRecovery') }}
			</Button>
		</form>
		<template #footer>
			<Button
				variant="outline"
				:disabled="loading"
				@click="finish(false)"
			>
				{{ $t('common.cancel') }}
			</Button>
			<Button
				type="submit"
				form="code-form"
				:loading="loading"
				data-testid="code-submit"
			>
				{{ $t('admin.twoFactor.confirm') }}
			</Button>
		</template>
	</Modal>
</template>
