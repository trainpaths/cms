import {
	createRouter,
	START_LOCATION,
	type RouteComponent,
	type RouteLocationNormalized,
	type Router,
	type RouterHistory,
} from 'vue-router'
import type { Pinia } from 'pinia'
import { usePublicPageStore } from './store'
import { pageTitle } from './head'
import { screenTitle } from '../lib/titles'
import { SCREENS } from './screens'
import PublicPage from './PublicPage.vue'
import { useSiteConfigStore } from '../stores/siteConfig'
import { usePublicPostsStore } from '../stores/posts'
import type { PublicPage as PageData } from '../lib/web-editor/core/types'
import type { Translate } from './head'

// lazy: plain visitors don't load the forms; router.isReady() resolves them before SSR and hydration
const screenViews: Record<string, () => Promise<RouteComponent>> = {
	login: () => import('./screens/Login.vue'),
	register: () => import('./screens/Register.vue'),
	'forgot-password': () => import('./screens/ForgotPassword.vue'),
	'reset-password': () => import('./screens/ResetPassword.vue'),
	'verify-email': () => import('./screens/VerifyEmail.vue'),
	'user-profile': () => import('./screens/UserProfile.vue'),
	'user-password': () => import('./screens/UserPassword.vue'),
	'newsletter-confirm': () => import('./screens/NewsletterConfirm.vue'),
	'newsletter-unsubscribe': () => import('./screens/NewsletterUnsubscribe.vue'),
}

/**
 * Public site router. Route names match the admin SPA (`home`, `public-page`) so the shared SiteHeader /
 * SiteFooter links work in both. The first navigation keeps the server-rendered state; later ones load
 * the page first, and anything the public site can't show (admin routes, unknown slugs, deeper paths)
 * becomes a full page load so the server decides. Customer screens (`screens/`) are client-side routes.
 */
export function createPublicRouter(history: RouterHistory, pinia: Pinia, t: Translate): Router {
	const screens = SCREENS.map((screen) => ({
		path: `/${screen.slug}`,
		name: screen.name,
		component: screenViews[screen.name]!,
		meta: { screen },
	}))
	const router = createRouter({
		history,
		routes: [
			{ path: '/', name: 'home', component: PublicPage },
			{ path: '/home', redirect: '/' },
			...screens,
			{ path: '/:slug', name: 'public-page', component: PublicPage },
			// deeper path: only reached on a not-found page the server rendered for it
			{ path: '/:pathMatch(.*)*', name: 'external', component: PublicPage },
		],
		scrollBehavior: (_to, _from, saved) => saved ?? { top: 0 },
	})

	// a page is shown once its navigation is confirmed: another link clicked meanwhile wins, whichever answers first
	const fetched = new WeakMap<RouteLocationNormalized, { slug: string; page: PageData }>()
	let latest: RouteLocationNormalized | undefined

	router.beforeEach(async (to, from) => {
		latest = to
		if (from === START_LOCATION) {
			// the server sent something else for this screen path (not-found: public auth off): render that, same URL
			if (to.meta.screen && to.meta.screen.slug !== usePublicPageStore(pinia).slug)
				return {
					name: 'external',
					params: { pathMatch: to.path.slice(1).split('/') },
					query: to.query,
					hash: to.hash,
				}
			return true
		}
		if (to.meta.screen) {
			// login/register return to the page the visitor came from
			const remember = (to.name === 'login' || to.name === 'register') && !from.meta.screen
			if (remember && to.query.redirect === undefined)
				return { path: to.path, query: { ...to.query, redirect: from.fullPath }, hash: to.hash }
			return true
		}
		const store = usePublicPageStore(pinia)
		if (to.name !== 'external') {
			const slug = to.name === 'home' ? 'home' : String(to.params.slug)
			// same page (hash/query) or a page that exists
			if (slug === store.slug) return true
			// the next page may show posts: at once, not after it is there (loaded once, side by side)
			const [page] = await Promise.all([store.fetchPage(slug), usePublicPostsStore(pinia).ensure()])
			// superseded: no full page load to a page nobody waits for
			if (to !== latest) return false
			if (page) {
				fetched.set(to, { slug, page })
				return true
			}
		}
		// href includes the history base (language prefix), fullPath doesn't
		window.location.assign(router.resolve(to).href)
		return false
	})

	router.afterEach((to, from, failure) => {
		if (from === START_LOCATION || failure) return
		const next = fetched.get(to)
		if (next) usePublicPageStore(pinia).set(next.slug, next.page)
		const config = useSiteConfigStore(pinia).config
		document.title = to.meta.screen
			? screenTitle(t(to.meta.screen.title), config)
			: pageTitle({ page: usePublicPageStore(pinia).page, config }, t)
	})

	return router
}
