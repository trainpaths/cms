/**
 * `@trainpaths/cms/newsletter`: for a site's own signup form, link pages and email design. Not part of `/site`, which
 * every visitor downloads.
 */
export { useNewsletterSignup } from './useNewsletterSignup'
export { useNewsletterMessages } from './messages'
export { default as EmailText } from './EmailText.vue'
export { emailCopyright, emailLinks, emailLogo, emailTextStyles, type NewsletterEmailContent } from './email'
