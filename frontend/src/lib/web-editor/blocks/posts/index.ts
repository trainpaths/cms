import { defineBlock } from '../../core/defineBlock'
import meta from './block.json'
import PostsEdit from './PostsEdit.vue'
import PostsIcon from './PostsIcon.vue'
import PostsSettings from './PostsSettings.vue'

/** Editor definition (registry). The public render component is `PostsView.vue`, found by `core/blockViews.ts`. */
export default defineBlock(meta, {
	icon: PostsIcon,
	attributes: {
		// posts with any of these tags ("news, events"); empty = all
		tags: { type: 'string', default: '' },
		// at most this many, newest first; 0 = all
		limit: { type: 'number', default: 6 },
		blockWidth: { type: 'string', default: 'default' },
		backgroundColor: { type: 'string', default: '' },
	},
	edit: PostsEdit,
	settings: PostsSettings,
})
