<script setup lang="ts">
import { computed, Comment, h } from 'vue'
import type { NewsletterEmailContent } from '../newsletter/email'
import { emailCopyright, emailLinks, emailLogo } from '../newsletter/email'
import EmailText from '../newsletter/EmailText.vue'
import { firmName } from '../lib/siteConfig'
import { themeColors } from '../lib/web-editor/core/colors'

/**
 * Design of every newsletter email: rendered by the renderer (`newsletter/renderEmail.ts`), and around the text editor in the
 * admin (slot = the text). Sites replace it with `src/overrides/NewsletterEmail.vue`. What mail clients understand:
 * tables, inline styles, px, PNG/JPEG images with absolute addresses; no classes, no `<style>`.
 */
const props = defineProps<{ email: NewsletterEmailContent }>()

const FONT = 'font-family:Arial,Helvetica,sans-serif'
// hex only: mail clients don't know oklch() and the like
const primary = themeColors.primary
const accent = primary?.startsWith('#') ? primary : '#333333'

const name = computed(() => firmName(props.email.config))
const logo = computed(() => emailLogo(props.email))

// Outlook on Windows ignores max-width: a fixed table around the card, for it alone
const outlookStart = () =>
	h(Comment, '[if mso]><table role="presentation" width="600" cellpadding="0" cellspacing="0"><tr><td><![endif]')
const outlookEnd = () => h(Comment, '[if mso]></td></tr></table><![endif]')
</script>

<template>
	<table
		role="presentation"
		width="100%"
		cellpadding="0"
		cellspacing="0"
		style="background: #f4f4f4"
	>
		<tbody>
			<tr>
				<td
					align="center"
					style="padding: 24px 12px"
				>
					<outlookStart />
					<table
						role="presentation"
						width="100%"
						cellpadding="0"
						cellspacing="0"
						style="max-width: 600px; background: #ffffff; border-radius: 8px"
					>
						<tbody>
							<tr v-if="logo || name">
								<td
									align="center"
									:style="`padding:32px 32px 0;${FONT};font-size:20px;font-weight:bold;color:#333333`"
								>
									<a
										:href="`${email.baseUrl}/`"
										style="color: #333333; text-decoration: none"
									>
										<img
											v-if="logo"
											:src="logo.url"
											:width="logo.width"
											:height="logo.height"
											:alt="name"
											:style="`display:inline-block;border:0;width:${logo.width}px;height:${logo.height}px`"
										/>
										<template v-else>{{ name }}</template>
									</a>
								</td>
							</tr>
							<tr>
								<td
									:style="`padding:32px 32px 16px;${FONT};font-size:16px;line-height:1.6;color:#333333;text-align:left;overflow-wrap:anywhere`"
								>
									<slot>
										<EmailText
											:doc="email.body"
											:base-url="email.baseUrl"
											:lang="email.lang"
										/>
									</slot>
									<p
										v-if="email.action"
										style="margin: 24px 0"
									>
										<a
											:href="email.action.url"
											:style="`display:inline-block;background:${accent};color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:4px;font-weight:bold`"
											>{{ email.action.label }}</a
										>
									</p>
								</td>
							</tr>
							<tr>
								<td
									align="center"
									:style="`padding:24px 32px;border-top:1px solid #e0e0e0;${FONT};font-size:12px;line-height:1.8;color:#767676`"
								>
									<a
										v-for="link in emailLinks(email, $t('newsletter.email.website'))"
										:key="link.url"
										:href="link.url"
										style="
											display: inline-block;
											margin: 0 8px;
											color: #0066cc;
											text-decoration: none;
										"
										>{{ link.label }}</a
									>
									<p style="margin: 12px 0 0">{{ emailCopyright(email.config) }}</p>
									<p
										v-if="email.unsubscribeUrl"
										style="margin: 0"
									>
										<a
											:href="email.unsubscribeUrl"
											style="color: #767676; text-decoration: underline"
											>{{ $t('newsletter.email.unsubscribe') }}</a
										>
									</p>
								</td>
							</tr>
						</tbody>
					</table>
					<outlookEnd />
				</td>
			</tr>
		</tbody>
	</table>
</template>
