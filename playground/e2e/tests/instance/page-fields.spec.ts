import { test, expect, createPage, publish } from '../../fixtures/staff.fixture'

// Page fields: the playground declares `footerNote` (cms.config.json) and its SiteFooter override shows it.

test('a page field: set in the page settings, live once published, read by an override', async ({
	staffPage: page,
	browser,
}) => {
	const slug = `e2e-fields-${crypto.randomUUID().slice(0, 8)}`
	await createPage(page)
	await page.getByTestId('page-slug').fill(slug)
	await page.getByTestId('page-slug').press('Enter')
	await publish(page)

	const visitor = await (await browser.newContext()).newPage()
	await visitor.goto(`/${slug}`)
	await expect(visitor.getByTestId('site-footer')).toBeVisible()
	await expect(visitor.getByTestId('playground-footer-note')).toHaveCount(0)

	await page.getByTestId('sidebar-tab-page').click()
	const note = page.getByTestId('page-fields').getByTestId('page-field-footerNote')
	await note.fill('Only on this page')
	await note.press('Tab')
	await publish(page)
	await visitor.reload()
	await expect(visitor.getByTestId('playground-footer-note')).toHaveText('Only on this page')

	// cleared: gone again after publishing
	await note.fill('')
	await note.press('Tab')
	await publish(page)
	await visitor.reload()
	await expect(visitor.getByTestId('playground-footer-note')).toHaveCount(0)
	await visitor.close()
})
