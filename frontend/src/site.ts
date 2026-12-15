// Public-site side: an instance's block *View.vue, src/templates/*.vue and src/overrides/*.vue. Server-rendered and
// shipped to visitors, so nothing here pulls in editor code (no window/document in setup either).
export { default as ViewBlockList } from './lib/web-editor/view/ViewBlockList.vue'
export { default as PageContent } from './views/PageContent.vue'
export { default as PostContent } from './views/PostContent.vue'
export { usePublicPostsStore } from './stores/posts'
export { filterPosts, parseTags, postDate } from './lib/posts'
export { useMediaImage } from './lib/web-editor/media/useMediaImage'
export { useSiteConfigStore } from './stores/siteConfig'
export { usePublicMenusStore } from './stores/menus'
export { default as SiteConfigEntry } from './components/SiteConfigEntry.vue'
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
export { firmName, configEntry, filledEntries, hasValue, addressLines, entryHref, entryText } from './lib/siteConfig'
export { resolveFooter, DEFAULT_FOOTER } from './lib/footer'
export type { FooterPage, ResolvedFooter } from './lib/footer'
export type { TemplatePage, TemplateProps } from './public/templates'
export type {
	BlockInstance,
	ConfigAddress,
	ConfigEntry,
	ConfigFieldType,
	FooterVariantDef,
	MediaRef,
	PageFooter,
	PageKind,
	PublicPostSummary,
	PublicMenu,
	PublicMenuItem,
	PublicPage,
	SiteConfig,
	SiteFooterConfig,
} from './lib/web-editor/core/types'
