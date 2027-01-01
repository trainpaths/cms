import { createRouter, createWebHistory, START_LOCATION, type NavigationGuard } from 'vue-router'
import { useAuthStore } from '../stores/auth'
import { useInstanceStore } from '../stores/instance'

/**
 * Admin SPA: staff (site owners) only. Customer screens (login, account pages) belong to the public site
 * (`src/public/screens/`).
 */

/**
 * Public pages are a separate, server-rendered app (src/public/): links into them are full page loads.
 * Landing here on the first navigation means the server sent the SPA for this URL (no such page) → 404.
 */
const toPublicSite: NavigationGuard = (to, from) => {
	if (from === START_LOCATION) return { name: 'not-found', params: { pathMatch: to.path.slice(1).split('/') } }
	window.location.assign(to.fullPath)
	return false
}

const staffOnly = { requiresAuth: true, requiresStaff: true }

const router = createRouter({
	history: createWebHistory(),
	routes: [
		{
			path: '/admin/login',
			name: 'admin-login',
			component: () => import('../views/admin/AdminLogin.vue'),
			meta: { guest: true },
		},
		{
			// public home = the page with slug `home` (seeded on a fresh install, DefaultPages.cs)
			path: '/',
			name: 'home',
			component: () => import('../views/NotFound.vue'),
			beforeEnter: toPublicSite,
		},
		{ path: '/home', redirect: '/' },
		{
			path: '/admin',
			name: 'dashboard',
			component: () => import('../views/Dashboard.vue'),
			meta: staffOnly,
		},
		{
			path: '/admin/profile',
			name: 'profile',
			component: () => import('../views/Profile.vue'),
			meta: staffOnly,
		},
		{
			path: '/admin/change-password',
			name: 'change-password',
			component: () => import('../views/ChangePassword.vue'),
			meta: staffOnly,
		},
		{
			// full screen: also while the recovery codes are shown, already signed in
			path: '/admin/two-factor',
			name: 'two-factor',
			component: () => import('../views/TwoFactorSetup.vue'),
			meta: { ...staffOnly, hideNav: true },
		},
		// Block editor
		{
			path: '/admin/pages',
			name: 'admin-pages',
			component: () => import('../views/admin/Pages.vue'),
			meta: staffOnly,
		},
		{
			// posts: the same list, for pages of kind post (they open in the same editor)
			path: '/admin/posts',
			name: 'admin-posts',
			component: () => import('../views/admin/Pages.vue'),
			props: { kind: 'post' },
			meta: staffOnly,
		},
		{
			path: '/admin/pages/:id',
			name: 'admin-page-editor',
			component: () => import('../views/admin/PageEditor.vue'),
			props: true,
			meta: { ...staffOnly, hideNav: true },
		},
		{
			path: '/admin/pages/:id/preview',
			name: 'admin-page-preview',
			component: () => import('../views/admin/PagePreview.vue'),
			props: true,
			meta: { ...staffOnly, hideNav: true },
		},
		{
			path: '/admin/media',
			name: 'admin-media',
			component: () => import('../views/admin/Media.vue'),
			meta: staffOnly,
		},
		{
			path: '/admin/menus',
			name: 'admin-menus',
			component: () => import('../views/admin/Menus.vue'),
			meta: staffOnly,
		},
		{
			path: '/admin/newsletter',
			name: 'admin-newsletter',
			component: () => import('../views/admin/Newsletter.vue'),
			meta: staffOnly,
			beforeEnter: (to) =>
				useInstanceStore().config.newsletter || {
					name: 'not-found',
					params: { pathMatch: to.path.slice(1).split('/') },
				},
		},
		{
			path: '/admin/configuration',
			name: 'admin-configuration',
			component: () => import('../views/admin/Configuration.vue'),
			meta: staffOnly,
		},
		{
			// Published CMS pages. Static routes above always win (vue-router ranks them higher);
			// the API also rejects slugs that collide with them (PageSlugs.Reserved).
			path: '/:slug',
			name: 'public-page',
			component: () => import('../views/NotFound.vue'),
			beforeEnter: toPublicSite,
		},
		{
			path: '/:pathMatch(.*)*',
			name: 'not-found',
			component: () => import('../views/NotFound.vue'),
		},
	],
})

router.beforeEach(async (to) => {
	const authStore = useAuthStore()

	if (to.meta.requiresAuth && !(await authStore.ensureSession())) {
		authStore.setRedirectAfterLogin(to.fullPath)
		return { name: 'admin-login' }
	}

	// a customer session: nothing for them here. Real page load: a redirect to `home` on the first navigation
	// would 404 (toPublicSite)
	if (to.meta.requiresStaff && authStore.authType !== 'staff') {
		window.location.replace('/')
		return false
	}

	// temporary password: the API refuses everything else until it is replaced
	if (to.meta.requiresStaff && authStore.user?.mustChangePassword && to.name !== 'change-password') {
		return { name: 'change-password' }
	}

	// no 2FA yet: the same, after the password
	if (
		to.meta.requiresStaff &&
		authStore.user?.twoFactorSetupRequired &&
		!authStore.user.mustChangePassword &&
		to.name !== 'two-factor'
	) {
		return { name: 'two-factor' }
	}

	// a valid token, not just one: expired with the refresh unanswered, the dashboard would send them back here, forever
	if (to.meta.guest && authStore.authType === 'staff' && authStore.hasValidAccessToken()) {
		return { name: 'dashboard' }
	}

	return true
})

export default router
