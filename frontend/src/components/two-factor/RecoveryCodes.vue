<script setup lang="ts">
import { Alert, Button, useToast } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import { saveBlob } from '../../lib/download'

/** Shows new recovery codes, the only time they are readable. */
const props = defineProps<{ codes: string[] }>()

const { t } = useI18n()
const { toast } = useToast()
// https / localhost only
const canCopy = !!navigator.clipboard

async function copy() {
	try {
		await navigator.clipboard.writeText(props.codes.join('\n'))
		toast({ message: t('admin.twoFactor.copied'), type: 'success' })
	} catch {
		toast({ message: t('admin.twoFactor.copyFailed'), type: 'error' })
	}
}

function download() {
	const text = `${t('admin.twoFactor.recoveryCodes')}: ${location.host}\n\n${props.codes.join('\n')}\n`
	saveBlob(new Blob([text], { type: 'text/plain' }), `recovery-codes-${location.hostname}.txt`)
}
</script>

<template>
	<div class="flex flex-col gap-16">
		<Alert type="warning">{{ $t('admin.twoFactor.recoveryHint') }}</Alert>
		<ul
			class="m-0 grid list-none grid-cols-2 gap-8 rounded-sm bg-gray-100 p-16 font-mono text-sm"
			data-testid="recovery-codes"
		>
			<li
				v-for="code in codes"
				:key="code"
			>
				{{ code }}
			</li>
		</ul>
		<div class="flex flex-wrap gap-8">
			<Button
				v-if="canCopy"
				variant="outline"
				text="primary"
				@click="copy"
			>
				{{ $t('admin.users.copy') }}
			</Button>
			<Button
				variant="outline"
				text="primary"
				data-testid="recovery-download"
				@click="download"
			>
				{{ $t('admin.backups.download') }}
			</Button>
		</div>
	</div>
</template>
