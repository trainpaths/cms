<script setup lang="ts">
import { ref, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { Alert, Button, Modal } from '@trainpaths/nb-ui'
import { useCodePrompt } from '../../lib/freshCode'
import { useAuthStore } from '../../stores/auth'
import CodeInput from './CodeInput.vue'

/** Asks for a 2FA code before a critical action (`askForCode`). Mounted once, in `App.vue`. */
const { open, finish } = useCodePrompt()
const auth = useAuthStore()
const { error, loading } = storeToRefs(auth)
const code = ref('')

watch(open, () => {
	code.value = ''
	auth.clearError()
})

async function submit() {
	if (loading.value) return
	if (await auth.confirmCode(code.value)) finish(true)
	else code.value = ''
}
</script>

<template>
	<Modal
		:open="open"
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
			<CodeInput v-model="code" />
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
