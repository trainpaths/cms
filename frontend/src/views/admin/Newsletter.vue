<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Alert, Button, Card, Icon, Input, Loading, Switch, useConfirm, useToast } from '@trainpaths/nb-ui'
import {
	deleteApiNewsletterEmailsById,
	getApiNewsletter,
	postApiNewsletterEmails,
	postApiNewsletterEmailsByIdTest,
	putApiNewsletterEmailsById,
	putApiNewsletterEmailsOrder,
	putApiNewsletterSettings,
} from '../../api/sdk.gen'
import type { NewsletterEmailItem, NewsletterOverview, RichTextNode } from '../../api/types.gen'
import { errorMessage } from '../../api-error'
import { plainText } from '../../lib/web-editor/core/richText'
import EmailForm from '../../components/newsletter/EmailForm.vue'
import SubscriberList from '../../components/newsletter/SubscriberList.vue'

/**
 * Admin → Newsletter (`newsletter.enabled` in the instance config): the emails of the series, the owner's settings, the
 * subscribers. Loaded once; every action changes its own part here instead of loading everything again.
 */
const { toast } = useToast()
const { confirm } = useConfirm()
const { t } = useI18n()

const state = ref<NewsletterOverview | null>(null)
const loadError = ref('')
const busy = ref(false)
/** Email in the form; 'new' = a new one, null = closed. */
const editing = ref<string | null>(null)

const intervalDays = ref<string | number>('')
const postEmails = ref(true)

onMounted(async () => {
	try {
		state.value = (await getApiNewsletter()).data
		intervalDays.value = String(state.value.settings.intervalDays)
		postEmails.value = state.value.settings.postEmails
	} catch (e) {
		loadError.value = errorMessage(e, t('admin.newsletter.loadFailed'))
	}
})

/** Runs an action with the busy flag; its error becomes a toast. */
async function run(action: (current: NewsletterOverview) => Promise<void>, failed = t('admin.newsletter.saveFailed')) {
	if (!state.value || busy.value) return
	busy.value = true
	try {
		await action(state.value)
	} catch (e) {
		toast({ message: errorMessage(e, failed), type: 'error' })
	} finally {
		busy.value = false
	}
}

const save = (body: { subject: string; body: RichTextNode }) =>
	run(async (current) => {
		if (editing.value === 'new') current.emails.push((await postApiNewsletterEmails({ body })).data)
		else {
			const { data } = await putApiNewsletterEmailsById({ path: { id: editing.value! }, body })
			current.emails = current.emails.map((email) => (email.id === data.id ? data : email))
		}
		editing.value = null
	})

const move = (index: number, by: -1 | 1) =>
	run(async (current) => {
		const emails = [...current.emails]
		emails.splice(index + by, 0, ...emails.splice(index, 1))
		await putApiNewsletterEmailsOrder({ body: { ids: emails.map((email) => email.id) } })
		current.emails = emails
	})

async function remove({ id, subject }: NewsletterEmailItem) {
	const ok = await confirm({
		title: t('admin.newsletter.deleteEmail', { subject }),
		message: t('common.cannotUndo'),
		confirmText: t('common.delete'),
		cancelText: t('common.cancel'),
		danger: true,
	})
	if (!ok) return
	await run(async (current) => {
		await deleteApiNewsletterEmailsById({ path: { id } })
		current.emails = current.emails.filter((email) => email.id !== id)
	})
}

const sendTest = ({ id, subject }: NewsletterEmailItem) =>
	run(async () => {
		const { data } = await postApiNewsletterEmailsByIdTest({ path: { id } })
		toast({ message: t('admin.newsletter.testSent', { subject, email: data.sentTo }), type: 'success' })
	}, t('admin.newsletter.testFailed'))

// an empty field is not 0 days: that would send the whole series at once
const intervalValid = computed(() => {
	const days = Number(intervalDays.value)
	return String(intervalDays.value).trim() !== '' && days >= 0 && days <= 365
})
const settingsDirty = computed(() => {
	const saved = state.value?.settings
	return !!saved && (Number(intervalDays.value) !== saved.intervalDays || postEmails.value !== saved.postEmails)
})
const saveSettings = () =>
	run(async (current) => {
		const body = { intervalDays: Number(intervalDays.value), postEmails: postEmails.value }
		current.settings = (await putApiNewsletterSettings({ body })).data
		toast({ message: t('admin.newsletter.settingsSaved'), type: 'success' })
	})

const preview = (email: NewsletterEmailItem) => (email.body.content ?? []).map(plainText).filter(Boolean).join(' ')
</script>

<template>
	<div
		class="mx-auto flex max-w-4xl flex-col gap-24 px-16 py-24 font-sans"
		data-testid="newsletter-admin"
	>
		<h1 class="m-0 text-2xl text-gray-900">{{ $t('admin.nav.newsletter') }}</h1>

		<Alert
			v-if="loadError"
			type="error"
		>
			{{ loadError }}
		</Alert>
		<Loading
			v-else-if="!state"
			:label="$t('common.loading')"
		/>

		<template v-else>
			<Alert
				v-if="!state.delivers"
				type="warning"
				data-testid="newsletter-no-smtp"
			>
				{{ $t('admin.newsletter.noSmtp') }}
			</Alert>

			<Card
				v-if="state.series"
				:title="$t('admin.newsletter.emails')"
			>
				<p class="mt-0 mb-12 text-sm text-gray-500">
					{{ $t('admin.newsletter.emailsHint', { n: state.settings.intervalDays }) }}
				</p>
				<p
					v-if="!state.emails.length && !editing"
					class="text-sm text-gray-400"
				>
					{{ $t('admin.newsletter.noEmails') }}
				</p>
				<ol class="m-0 flex list-none flex-col divide-y divide-gray-200 p-0">
					<li
						v-for="(email, index) in state.emails"
						:key="email.id"
						class="py-8"
						data-testid="newsletter-email"
					>
						<EmailForm
							v-if="editing === email.id"
							:subject="email.subject"
							:body="email.body"
							:busy="busy"
							@save="save"
							@cancel="editing = null"
						/>
						<div
							v-else
							class="flex flex-wrap items-center gap-8"
						>
							<span class="w-24 shrink-0 text-sm font-semibold text-gray-400">{{ index + 1 }}.</span>
							<div class="min-w-160 flex-1">
								<div class="text-sm font-medium break-words text-gray-900">{{ email.subject }}</div>
								<div class="line-clamp-1 text-xs text-gray-500">{{ preview(email) }}</div>
							</div>
							<div class="flex shrink-0 items-center">
								<Button
									variant="ghost"
									size="sm"
									square
									:disabled="busy || index === 0"
									:title="$t('admin.moveUp')"
									:aria-label="$t('admin.moveUp')"
									data-testid="newsletter-up"
									@click="move(index, -1)"
								>
									<Icon
										name="arrow"
										:rotate="90"
									/>
								</Button>
								<Button
									variant="ghost"
									size="sm"
									square
									:disabled="busy || index === state.emails.length - 1"
									:title="$t('admin.moveDown')"
									:aria-label="$t('admin.moveDown')"
									data-testid="newsletter-down"
									@click="move(index, 1)"
								>
									<Icon
										name="arrow"
										:rotate="270"
									/>
								</Button>
								<Button
									variant="ghost"
									size="sm"
									:disabled="busy || !state.delivers"
									data-testid="newsletter-test"
									@click="sendTest(email)"
								>
									{{ $t('admin.newsletter.test') }}
								</Button>
								<Button
									variant="ghost"
									size="sm"
									square
									:disabled="busy || !!editing"
									:title="$t('common.edit')"
									:aria-label="$t('common.edit')"
									data-testid="newsletter-edit"
									@click="editing = email.id"
								>
									<Icon name="edit" />
								</Button>
								<Button
									variant="ghost"
									size="sm"
									square
									text="danger"
									:disabled="busy"
									:title="$t('common.delete')"
									:aria-label="$t('common.delete')"
									data-testid="newsletter-delete"
									@click="remove(email)"
								>
									<Icon name="trash" />
								</Button>
							</div>
						</div>
					</li>
				</ol>
				<EmailForm
					v-if="editing === 'new'"
					class="mt-12"
					subject=""
					:body="null"
					:busy="busy"
					@save="save"
					@cancel="editing = null"
				/>
				<Button
					v-else
					class="mt-12"
					:disabled="busy || !!editing"
					data-testid="newsletter-add"
					@click="editing = 'new'"
				>
					{{ $t('admin.newsletter.add') }}
				</Button>
			</Card>

			<Card :title="$t('admin.newsletter.settings')">
				<form
					class="m-0 flex flex-col gap-12"
					@submit.prevent="saveSettings"
				>
					<label
						v-if="state.series"
						class="flex items-center justify-between gap-12 text-sm"
					>
						{{ $t('admin.newsletter.interval') }}
						<span class="w-80 shrink-0">
							<Input
								v-model="intervalDays"
								type="number"
								min="0"
								max="365"
								step="0.5"
								:invalid="!intervalValid"
								data-testid="newsletter-interval"
							/>
						</span>
					</label>
					<Switch
						v-if="state.postEmails"
						v-model="postEmails"
						:label="$t('admin.newsletter.postEmails')"
						:description="$t('admin.newsletter.postEmailsHint')"
					/>
					<div>
						<Button
							type="submit"
							:disabled="busy || !settingsDirty || !intervalValid"
							data-testid="newsletter-settings-save"
						>
							{{ $t('common.save') }}
						</Button>
					</div>
				</form>
			</Card>

			<SubscriberList
				:emails="state.emails"
				:series="state.series"
			/>
		</template>
	</div>
</template>
