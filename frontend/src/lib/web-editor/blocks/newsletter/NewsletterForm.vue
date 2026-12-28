<script setup lang="ts">
import { computed, useId } from 'vue'
import { Button, Input } from '@trainpaths/nb-ui'
import type { BlockInstance } from '../../core/types'

/** Markup of the signup form, shared by the public view and the editor. */
const props = defineProps<{
	block: BlockInstance
	status?: 'idle' | 'sending' | 'done'
	error?: string
	confirmationNeeded?: boolean
}>()
defineEmits<{ submit: [] }>()
const email = defineModel<string>('email', { default: '' })
const website = defineModel<string>('website', { default: '' })

const id = useId()
const text = computed(() => (key: string) => String(props.block.attributes[key] ?? '').trim())
</script>

<template>
	<div class="p-16">
		<h2 class="mt-0 mb-12 text-xl font-semibold">{{ text('title') || $t('newsletter.form.title') }}</h2>
		<p
			v-if="status === 'done'"
			class="m-0"
			role="status"
			data-testid="newsletter-done"
		>
			{{ confirmationNeeded ? $t('newsletter.form.confirm') : text('success') || $t('newsletter.form.done') }}
		</p>
		<form
			v-else
			class="m-0"
			novalidate
			@submit.prevent="$emit('submit')"
		>
			<label
				:for="id"
				class="mb-4 block text-sm"
				>{{ text('label') || $t('newsletter.form.email') }}</label
			>
			<div class="flex flex-col gap-8 @sm:flex-row">
				<div class="min-w-0 grow">
					<Input
						:id="id"
						v-model="email"
						type="email"
						autocomplete="email"
						maxlength="254"
						:invalid="!!error"
						data-testid="newsletter-email"
					/>
				</div>
				<Button
					type="submit"
					:loading="status === 'sending'"
					:disabled="status === 'sending'"
					data-testid="newsletter-submit"
				>
					{{
						status === 'sending'
							? $t('newsletter.form.submitting')
							: text('button') || $t('newsletter.form.submit')
					}}
				</Button>
			</div>
			<!-- bots fill every field; nobody else gets here -->
			<input
				v-model="website"
				type="text"
				name="website"
				tabindex="-1"
				autocomplete="off"
				aria-hidden="true"
				class="absolute -left-9999 size-1 opacity-0"
			/>
			<p
				v-if="error"
				class="mt-8 mb-0 text-sm text-red-700"
				role="alert"
				data-testid="newsletter-error"
			>
				{{ error }}
			</p>
		</form>
	</div>
</template>
