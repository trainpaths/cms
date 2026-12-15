import { test, expect, createPage, publish, type Page } from '../../fixtures/staff.fixture'

// Footer variants: the playground offers `default` (the package footer) and `minimal` (its SiteFooter override, one
// line of text). The site config is one site-wide row: the test restores the defaults at the end.

async function configure(page: Page, pages: string, posts: string, text: string) {
	await page.goto('/admin/configuration')
	const footer = page.getByTestId('config-footer')
	await footer.getByTestId('config-footer-pages').selectOption(pages)
	await footer.getByTestId('config-footer-posts').selectOption(posts)
	await footer.getByTestId('config-footer-minimal-text').fill(text)
	if (await page.getByTestId('config-save').isEnabled()) {
		await page.getByTestId('config-save').click()
		await expect(page.getByText('Configuration saved')).toBeVisible()
	}
}

test("a page's footer: the site default for pages, its own choice, its own text over the site's", async ({
	staffPage: page,
	browser,
}) => {
	const unique = crypto.randomUUID().slice(0, 8)
	const siteText = `Site line ${unique}`
	await configure(page, 'default', 'minimal', siteText)

	const slug = `e2e-footer-${unique}`
	await createPage(page)
	await page.getByTestId('page-slug').fill(slug)
	await page.getByTestId('page-slug').press('Enter')
	await publish(page)

	const visitor = await (await browser.newContext()).newPage()
	await visitor.goto(`/${slug}`)
	await expect(visitor.getByTestId('site-footer')).toBeVisible()
	await expect(visitor.getByTestId('playground-footer-minimal')).toHaveCount(0)

	// the page picks the minimal footer: the site's text until it sets its own
	await page.getByTestId('sidebar-tab-page').click()
	const settings = page.getByTestId('page-footer-settings')
	await settings.getByTestId('page-footer-variant').selectOption('minimal')
	await expect(settings.getByTestId('page-footer-text')).toHaveAttribute('placeholder', siteText)
	await publish(page)
	await visitor.reload()
	await expect(visitor.getByTestId('playground-footer-minimal')).toHaveText(siteText)
	await expect(visitor.getByTestId('site-footer')).toHaveCount(0)

	await settings.getByTestId('page-footer-text').fill('Only on this page')
	await publish(page)
	await visitor.reload()
	await expect(visitor.getByTestId('playground-footer-minimal')).toHaveText('Only on this page')

	await configure(page, 'default', 'default', '')
	await visitor.close()
})
