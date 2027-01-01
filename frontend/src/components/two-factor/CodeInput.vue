<script setup lang="ts">
import { FormField, Input } from '@trainpaths/nb-ui'

/** Code of the authenticator app; `recovery`: also (or only) takes a recovery code. */
const code = defineModel<string>({ required: true })
defineProps<{ recovery?: boolean }>()
</script>

<template>
	<FormField :label="recovery ? $t('admin.twoFactor.recoveryCode') : $t('admin.twoFactor.code')">
		<!-- keyed: switching starts a new field with the right keyboard -->
		<Input
			:key="String(recovery)"
			v-model="code"
			class="font-mono"
			:inputmode="recovery ? 'text' : 'numeric'"
			:autocomplete="recovery ? 'off' : 'one-time-code'"
			:placeholder="recovery ? 'xxxxx-xxxxx' : '123456'"
			maxlength="32"
			spellcheck="false"
			required
			autofocus
			data-testid="two-factor-code"
		/>
	</FormField>
</template>
