import { test, expect, createPage, publish } from '../../fixtures/staff.fixture'

test('pages list: View opens the preview for drafts, the public page once published', async ({ staffPage: page }) => {
	const title = await createPage(page)
	const slug = `e2e-${crypto.randomUUID().slice(0, 8)}`
	await page.getByTestId('page-slug').fill(slug)
	// leaving before the answer cancels the save
	const saved = page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/api/pages/'))
	await page.getByTestId('page-slug').press('Enter')
	expect((await saved).ok()).toBe(true)
	const editorUrl = page.url()

	await page.goto('/admin/pages')
	const row = page.getByTestId('page-row').filter({ hasText: title })
	await expect(row.getByTestId('page-view')).toHaveAttribute('href', `${new URL(editorUrl).pathname}/preview`)

	await page.goto(editorUrl)
	await publish(page)
	await page.goto('/admin/pages')
	const view = row.getByTestId('page-view')
	await expect(view).toHaveAttribute('href', `/${slug}`)

	const [tab] = await Promise.all([page.waitForEvent('popup'), view.click()])
	await expect(tab.getByRole('heading', { name: title, level: 1 })).toBeVisible()
})
