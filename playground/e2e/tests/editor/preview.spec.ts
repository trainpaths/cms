import { test, expect, createPage, insertBlock, texts } from '../../fixtures/staff.fixture'

test('Preview saves first and shows the edits; when that fails it stays in the editor', async ({
	staffPage: page,
	context,
}) => {
	await createPage(page)
	await insertBlock(page, 'Text')
	const preview = page.getByTestId('page-view')

	await texts(page).first().fill('Written right before the preview')
	const opened = context.waitForEvent('page')
	await preview.click()
	const tab = await opened
	await expect(tab).toHaveURL(/\/preview$/)
	await expect(tab.getByText('Written right before the preview')).toBeVisible()
	await tab.close()

	await page.route('**/api/pages/*', (route) =>
		route.request().method() === 'PUT' ? route.abort() : route.fallback(),
	)
	await texts(page).first().fill('Not saved')
	await preview.click()
	await expect(page.getByRole('alert')).toBeVisible()
	await expect.poll(() => context.pages().length).toBe(1)
	await expect(texts(page).first()).toHaveText('Not saved')
})
