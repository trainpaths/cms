import { defineBlock } from '../../core/defineBlock'
import meta from './block.json'
import NewsletterEdit from './NewsletterEdit.vue'
import NewsletterIcon from './NewsletterIcon.vue'
import NewsletterSettings from './NewsletterSettings.vue'

/**
 * Newsletter signup form. Texts left empty show the site's standard ones (`newsletter.form.*`) in the visitor's language.
 * Only offered with `newsletter.enabled` (stores/instance.ts).
 */
export default defineBlock(meta, {
	icon: NewsletterIcon,
	attributes: {
		title: { type: 'string', default: '', translatable: true },
		label: { type: 'string', default: '', translatable: true },
		button: { type: 'string', default: '', translatable: true },
		success: { type: 'string', default: '', translatable: true },
		blockWidth: { type: 'string', default: 'default' },
		backgroundColor: { type: 'string', default: '' },
		textColor: { type: 'string', default: '' },
	},
	edit: NewsletterEdit,
	settings: NewsletterSettings,
})
