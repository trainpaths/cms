import { test, expect, createPage, publish } from '../../fixtures/staff.fixture'

// Page fields: the playground declares `footerNote` + `footerNoteAlign` (cms.config.json, group Footer), its SiteFooter
// override shows them.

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
	const shown = visitor.getByTestId('playground-footer-note')
	await expect(shown).toHaveText('Only on this page')
	await expect(shown).toHaveCSS('text-align', 'center')

	// a section of their own; the select shows its default and has no "None"
	await expect(page.getByRole('button', { name: 'Footer', exact: true })).toBeVisible()
	await expect(page.getByText('More settings')).toHaveCount(0)
	const align = page.getByTestId('page-field-footerNoteAlign')
	await expect(align).toHaveValue('center')
	await expect(align.locator('option')).toHaveText(['Left', 'Centre'])
	await align.selectOption('left')
	await publish(page)
	await visitor.reload()
	await expect(shown).toHaveCSS('text-align', 'left')

	// cleared: gone again after publishing
	await note.fill('')
	await note.press('Tab')
	await publish(page)
	await visitor.reload()
	await expect(visitor.getByTestId('playground-footer-note')).toHaveCount(0)
	await visitor.close()
})
