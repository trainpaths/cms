import { test, expect } from '@playwright/test'

// Public pages are pre-rendered by the renderer service and served as HTML (PublicHtmlController).
test.describe('Server-rendered public pages', () => {
	test.describe('without JavaScript', () => {
		test.use({ javaScriptEnabled: false })

		test('content, title and link-preview tags are in the HTML', async ({ page }) => {
			await page.goto('/privacy-policy')
			await expect(page.getByRole('heading', { name: 'Privacy Policy', level: 1 })).toBeVisible()
			await expect(page).toHaveTitle('Privacy Policy')
			await expect(page.locator('meta[property="og:title"]')).toHaveAttribute('content', 'Privacy Policy')
			await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', /\/privacy-policy$/)
		})

		test('customer screens are in the HTML too', async ({ page }) => {
			await page.goto('/login')
			await expect(page.getByRole('heading', { name: 'Login', exact: true })).toBeVisible()
			await expect(page.getByPlaceholder('Password')).toBeVisible()
			await expect(page.getByTestId('site-header')).toBeVisible()
			await expect(page).toHaveTitle(/^Log in/)
			await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', 'noindex')

			// account pages: the layout + a shell, the data loads after hydration
			await page.goto('/user/profile')
			await expect(page.getByRole('heading', { name: 'Profile' })).toBeVisible()
		})

		test('unknown pages are a real 404', async ({ page }) => {
			const response = await page.goto('/no-such-page-e2e')
			expect(response?.status()).toBe(404)
			await expect(page.getByText('Page not found')).toBeVisible()

			// no page can have these addresses
			for (const path of ['/foo.php', '/.env', '/posts/foo_bar', '/a/b/c/d', '/foo%0Abar', '/privacy-policy/x']) {
				const answer = await page.goto(path)
				expect(answer?.status(), path).toBe(404)
				await expect(page.getByText('Page not found')).toBeVisible()
			}
		})
	})

	test('hydrates without mismatches and navigates client-side', async ({ page }) => {
		const problems: string[] = []
		page.on('console', (msg) => {
			if (msg.type() === 'error' || /hydration/i.test(msg.text())) problems.push(msg.text())
		})
		await page.goto('/')
		await expect(page.getByRole('heading', { name: 'Home', level: 1 })).toBeVisible()

		// a document request would mean a full page load
		const documents: string[] = []
		page.on('request', (req) => {
			if (req.resourceType() === 'document') documents.push(req.url())
		})
		await page.getByTestId('site-footer-link').filter({ hasText: 'Legal' }).click()
		await expect(page.getByRole('heading', { name: 'Legal', level: 1 })).toBeVisible()
		await expect(page).toHaveTitle('Legal')
		expect(documents).toEqual([])
		expect(problems).toEqual([])
	})

	test('customer screens hydrate without mismatches', async ({ page }) => {
		const problems: string[] = []
		page.on('console', (msg) => {
			if (msg.type() === 'error' || /hydration/i.test(msg.text())) problems.push(msg.text())
		})
		for (const path of ['/login?redirect=/legal', '/register', '/reset-password?token=abc', '/user/profile']) {
			await page.goto(path)
			await expect(page.getByRole('heading').first()).toBeVisible()
		}
		// reset link with a token shows the form, not the "invalid link" notice the stored HTML can't know about
		await page.goto('/reset-password?token=abc')
		await expect(page.getByText(/invalid or incomplete/i)).toBeHidden()
		expect(problems).toEqual([])
	})

	test('robots.txt and sitemap.xml', async ({ request }) => {
		const robots = await request.get('/robots.txt')
		expect(robots.headers()['content-type']).toContain('text/plain')
		expect(await robots.text()).toMatch(/^Sitemap: http.+\/sitemap\.xml$/m)

		const sitemap = await request.get('/sitemap.xml')
		expect(sitemap.headers()['content-type']).toContain('application/xml')
		expect(await sitemap.text()).toMatch(/<loc>http[^<]+\/privacy-policy<\/loc>/)
	})

	test('app routes still get the admin SPA', async ({ page }) => {
		await page.goto('/admin/login')
		await expect(page.getByRole('heading', { name: 'Admin Login' })).toBeVisible()
		const id = '00000000-0000-0000-0000-000000000000'
		for (const path of ['/admin', '/admin/pages', `/admin/pages/${id}/preview`])
			expect((await page.request.get(path)).status(), path).toBe(200)
	})
})
