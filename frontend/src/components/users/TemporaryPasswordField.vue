<script setup lang="ts">
import { Button, FormField, Input, useToast } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import { generatePassword, STAFF_PASSWORD_MIN } from '../../lib/password'

/** Temporary password of an admin account. Readable on purpose: the super admin has to pass it on. */
const password = defineModel<string>({ required: true })
defineProps<{ autofocus?: boolean }>()

const { t } = useI18n()
const { toast } = useToast()
// https / localhost only
const canCopy = !!navigator.clipboard

async function copy() {
	try {
		await navigator.clipboard.writeText(password.value)
		toast({ message: t('admin.users.copied'), type: 'success' })
	} catch {
		toast({ message: t('admin.users.copyFailed'), type: 'error' })
	}
}
</script>

<template>
	<FormField
		:label="$t('admin.users.temporaryPassword')"
		:hint="$t('admin.users.passwordHint', { min: STAFF_PASSWORD_MIN })"
	>
		<div class="flex flex-wrap gap-8">
			<Input
				v-model="password"
				class="min-w-160 flex-1 font-mono"
				required
				:minlength="STAFF_PASSWORD_MIN"
				maxlength="128"
				autocomplete="off"
				spellcheck="false"
				:autofocus="autofocus"
				data-testid="user-password"
			/>
			<Button
				variant="outline"
				text="primary"
				data-testid="user-password-generate"
				@click="password = generatePassword()"
			>
				{{ $t('admin.users.generate') }}
			</Button>
			<Button
				v-if="canCopy"
				variant="outline"
				text="primary"
				:disabled="!password"
				@click="copy"
			>
				{{ $t('admin.users.copy') }}
			</Button>
		</div>
	</FormField>
</template>
