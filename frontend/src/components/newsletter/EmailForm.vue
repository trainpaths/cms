<script setup lang="ts">
import { computed, defineAsyncComponent, onMounted } from 'vue'
import { Button, InfoTip, Input, Loading } from '@trainpaths/nb-ui'
import type { RichTextNode } from '../../lib/web-editor/core/types'
import { emailTextStyles, type NewsletterEmailContent } from '../../newsletter/email'
import { DEFAULT_LANGUAGE } from '../../i18n/languages'
import { useSiteConfigStore } from '../../stores/siteConfig'
import NewsletterEmail from '../NewsletterEmail.vue'

/**
 * Subject + text of one series email. The text is written inside the email as it will look (`NewsletterEmail.vue`). The
 * draft is the parent's: it asks before leaving with unsaved changes.
 */
defineProps<{ busy: boolean; canSave: boolean }>()
defineEmits<{ save: []; cancel: [] }>()
const draft = defineModel<{ subject: string; body: RichTextNode | null }>({ required: true })

// the posts' editor: Tiptap is a chunk of its own
const RichTextEditor = defineAsyncComponent({
	loader: () => import('../../lib/web-editor/editor/richText/RichTextEditor.vue'),
	loadingComponent: Loading,
})

const siteConfig = useSiteConfigStore()
onMounted(() => void siteConfig.load())

const email = computed((): NewsletterEmailContent => ({
	kind: 'series',
	lang: DEFAULT_LANGUAGE.code,
	subject: draft.value.subject,
	body: null,
	action: null,
	post: null,
	unsubscribeUrl: '#',
	// images from this origin
	baseUrl: '',
	config: siteConfig.config,
}))

const css = Object.entries(emailTextStyles)
	.map(([tag, style]) => `.email-text .rich-text ${tag === 'a' ? '' : '> '}${tag}{${style}}`)
	.join('\n')
</script>

<template>
	<!-- no <form>: the editor contains one (link field), its submit would save the email -->
	<div
		class="flex flex-col gap-12"
		data-testid="newsletter-email-form"
	>
		<label class="flex flex-col gap-4 text-sm font-medium text-gray-700">
			{{ $t('admin.newsletter.subject') }}
			<Input
				:model-value="draft.subject"
				maxlength="200"
				data-testid="newsletter-subject"
				@update:model-value="draft = { ...draft, subject: String($event) }"
			/>
		</label>
		<div class="flex flex-col gap-4">
			<div class="flex items-center gap-4">
				<span class="text-sm font-medium text-gray-700">{{ $t('admin.newsletter.text') }}</span>
				<InfoTip :text="$t('admin.newsletter.textHint')" />
			</div>
			<component :is="'style'">{{ css }}</component>
			<!-- the preview's links lead away from the unsaved text -->
			<div @click.capture="($event.target as HTMLElement).closest('a') && $event.preventDefault()">
				<NewsletterEmail :email="email">
					<div class="email-text">
						<RichTextEditor
							:doc="draft.body"
							:placeholder="$t('admin.newsletter.textPlaceholder')"
							:lang="DEFAULT_LANGUAGE.tag"
							@update="draft = { ...draft, body: $event }"
						/>
					</div>
				</NewsletterEmail>
			</div>
		</div>
		<div class="flex gap-8">
			<Button
				:loading="busy"
				:disabled="busy || !canSave"
				data-testid="newsletter-email-save"
				@click="$emit('save')"
			>
				{{ $t('common.save') }}
			</Button>
			<Button
				variant="ghost"
				:disabled="busy"
				@click="$emit('cancel')"
			>
				{{ $t('common.cancel') }}
			</Button>
		</div>
	</div>
</template>
