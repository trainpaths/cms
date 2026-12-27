import { defineBlock } from '../../core/defineBlock'
import meta from './block.json'
import ParagraphEdit from './ParagraphEdit.vue'
import ParagraphIcon from './ParagraphIcon.vue'

/**
 * The Text block. Still named `paragraph`, with its text in `text`: stored pages, seeds and `blocks.exclude` stay valid.
 * Texts from before the documents are plain strings, aligned by an `alignment` attribute (`toRichText`).
 */
export default defineBlock(meta, {
	icon: ParagraphIcon,
	attributes: {
		text: { type: 'richText', default: '', translatable: true },
		blockWidth: { type: 'string', default: 'default' },
		backgroundColor: { type: 'string', default: '' },
		textColor: { type: 'string', default: '' },
	},
	edit: ParagraphEdit,
})
