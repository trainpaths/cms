<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Alert, Badge, Button, Card, EmptyState, Icon, Input, Loading, Pagination, useConfirm } from '@trainpaths/nb-ui'
import {
	deleteApiNewsletterSubscribersById,
	getApiNewsletterSubscribers,
	getApiNewsletterSubscribersExport,
} from '../../api/sdk.gen'
import type { NewsletterEmailItem, NewsletterSubscriberItem } from '../../api/types.gen'
import { errorMessage } from '../../api-error'
import { useFormat } from '../../i18n'
import { saveBlob } from '../../lib/download'

/** Newsletter addresses, newest first: search, remove, export. */
const props = defineProps<{ emails: NewsletterEmailItem[]; series: boolean }>()

const PAGE_SIZE = 50 // NewsletterService.PageSize

const { t } = useI18n()
const format = useFormat()
const { confirm } = useConfirm()

const items = ref<NewsletterSubscriberItem[] | null>(null)
const total = ref(0)
const page = ref(1)
const search = ref('')
const error = ref('')

let latest = 0
async function load(): Promise<void> {
	const request = ++latest
	try {
		const { data } = await getApiNewsletterSubscribers({
			query: { search: search.value.trim() || undefined, page: page.value },
		})
		// a slower, older answer must not replace a newer one
		if (request !== latest) return
		// last row of the last page removed
		const pages = Math.max(1, Math.ceil(data.total / PAGE_SIZE))
		if (page.value > pages) {
			page.value = pages
			return load()
		}
		items.value = data.items
		total.value = data.total
		error.value = ''
	} catch (e) {
		if (request === latest) error.value = errorMessage(e, t('admin.newsletter.loadFailed'))
	}
}
onMounted(load)

function goTo(target: number) {
	page.value = target
	void load()
}

let timer: ReturnType<typeof setTimeout> | undefined
watch(search, () => {
	clearTimeout(timer)
	timer = setTimeout(() => goTo(1), 250)
})
onBeforeUnmount(() => clearTimeout(timer))

async function remove({ id, email }: NewsletterSubscriberItem) {
	const ok = await confirm({
		title: t('admin.newsletter.deleteSubscriber', { email }),
		message: t('admin.newsletter.deleteSubscriberHint'),
		confirmText: t('common.delete'),
		cancelText: t('common.cancel'),
		danger: true,
	})
	if (!ok) return
	try {
		await deleteApiNewsletterSubscribersById({ path: { id } })
		await load()
	} catch (e) {
		error.value = errorMessage(e, t('admin.newsletter.saveFailed'))
	}
}

const exporting = ref(false)
/** The whole list, whatever is searched for. */
async function exportCsv() {
	exporting.value = true
	try {
		const { data } = await getApiNewsletterSubscribersExport({ parseAs: 'blob' })
		saveBlob(data as Blob, `newsletter-subscribers-${new Date().toISOString().slice(0, 10)}.csv`)
		error.value = ''
	} catch (e) {
		error.value = errorMessage(e, t('admin.newsletter.exportFailed'))
	} finally {
		exporting.value = false
	}
}

function details(s: NewsletterSubscriberItem): string {
	const next = props.emails.find((email) => email.id === s.nextEmailId)
	return [
		t('admin.newsletter.signedUp', { date: format.date(s.createdAt) }),
		s.lastSentAt ? t('admin.newsletter.lastSent', { date: format.dateTime(s.lastSentAt) }) : '',
		!props.series || !props.emails.length
			? ''
			: next
				? t('admin.newsletter.next', { subject: next.subject })
				: t('admin.newsletter.allSent'),
	]
		.filter(Boolean)
		.join(' · ')
}
</script>

<template>
	<Card data-testid="newsletter-subscribers">
		<template #header>
			<div class="flex flex-wrap items-center justify-between gap-8">
				<h3 class="m-0 text-base font-semibold text-black">{{ $t('admin.newsletter.subscribers') }}</h3>
				<Button
					v-if="items?.length || search"
					variant="outline"
					size="sm"
					:loading="exporting"
					:disabled="exporting"
					data-testid="newsletter-export"
					@click="exportCsv"
				>
					<Icon name="download" />
					{{ $t('admin.newsletter.export') }}
				</Button>
			</div>
		</template>
		<Alert
			v-if="error"
			type="error"
			class="mb-12"
		>
			{{ error }}
		</Alert>
		<Loading
			v-else-if="!items"
			:label="$t('common.loading')"
		/>
		<template v-if="items">
			<Input
				v-model="search"
				type="search"
				class="mb-12"
				maxlength="254"
				:placeholder="$t('admin.newsletter.search')"
				:aria-label="$t('admin.newsletter.search')"
				data-testid="newsletter-search"
			>
				<template #prefix><Icon name="search" /></template>
			</Input>
			<EmptyState
				v-if="!items.length"
				:title="search ? $t('admin.newsletter.noMatch') : $t('admin.newsletter.noSubscribers')"
			/>
			<ul
				v-else
				class="m-0 flex list-none flex-col divide-y divide-gray-200 p-0"
			>
				<li
					v-for="s in items"
					:key="s.id"
					class="flex items-center gap-8 py-8"
					data-testid="newsletter-subscriber"
				>
					<div class="min-w-0 flex-1">
						<div class="flex flex-wrap items-center gap-8">
							<span class="text-sm font-medium break-all">{{ s.email }}</span>
							<Badge
								v-if="!s.confirmed"
								size="sm"
								variant="outline"
								>{{ $t('admin.newsletter.unconfirmed') }}</Badge
							>
							<Badge
								v-if="s.rejected"
								size="sm"
								color="danger"
								>{{
									s.dueAt
										? $t('admin.newsletter.rejected', { date: format.dateTime(s.dueAt) })
										: $t('admin.newsletter.givenUp')
								}}</Badge
							>
						</div>
						<div class="mt-2 text-xs break-words text-black/60">{{ details(s) }}</div>
					</div>
					<Button
						variant="ghost"
						size="sm"
						square
						text="danger"
						:title="$t('common.delete')"
						:aria-label="$t('common.delete')"
						data-testid="newsletter-subscriber-delete"
						@click="remove(s)"
					>
						<Icon name="trash" />
					</Button>
				</li>
			</ul>
			<Pagination
				v-if="total > PAGE_SIZE"
				class="mt-12"
				:page="page"
				:total="total"
				:page-size="PAGE_SIZE"
				@update:page="goTo"
			/>
		</template>
	</Card>
</template>
