// Public-site side: an instance's block *View.vue, src/templates/*.vue and src/overrides/*.vue. Server-rendered and
// shipped to visitors, so nothing here pulls in editor code (no window/document in setup either).
export { default as ViewBlockList } from './lib/web-editor/view/ViewBlockList.vue'
export { default as PageContent } from './views/PageContent.vue'
export { default as PostContent } from './views/PostContent.vue'
export { default as RichTextView } from './lib/web-editor/view/RichTextView.vue'
export { usePublicPostsStore } from './stores/posts'
export { filterPosts, parseTags, postDate, postLink } from './lib/posts'
export { default as MediaImage } from './components/MediaImage.vue'
export {
	imageAttrs,
	fittedImageAttrs,
	providePageImages,
	usePageImages,
	columnSizes,
	type ImageAttrs,
} from './lib/images'
export { useMediaStore } from './stores/media'
export { useMediaImage } from './lib/web-editor/media/useMediaImage'
export { useSiteConfigStore } from './stores/siteConfig'
export { usePublicMenusStore } from './stores/menus'
export { default as SiteConfigEntry } from './components/SiteConfigEntry.vue'
export { default as SocialIcon } from './components/SocialIcon.vue'
export { default as LanguageDropdown } from './components/LanguageDropdown.vue'
export {
	LANGUAGES,
	DEFAULT_LANGUAGE,
	IS_LOCALIZED,
	languageLabel,
	useLanguageSwitch,
	type Language,
	type LanguageSwitch,
} from './i18n'
export { localePath } from './public/locale'
export { safeHref } from './lib/web-editor/core/links'
export { toRichText } from './lib/web-editor/core/richText'
export { firmName, configEntry, filledEntries, hasValue, addressLines, entryHref, entryText } from './lib/siteConfig'
export { mainHeading } from './lib/titles'
export type { TemplatePage, TemplateProps } from './public/templates'
export type {
	BlockInstance,
	ConfigAddress,
	ConfigEntry,
	ConfigFieldType,
	MediaRef,
	PageKind,
	PublicPostSummary,
	PublicMenu,
	PublicMenuItem,
	PublicPage,
	RichTextNode,
	SiteConfig,
} from './lib/web-editor/core/types'
