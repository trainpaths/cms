import { test, expect, createPage, insertBlock, texts, type Page } from '../../fixtures/staff.fixture'

const back = (page: Page) => page.getByRole('button', { name: 'Back', exact: true })

test('Back saves first: nothing is lost before the autosave ran', async ({ staffPage: page }) => {
	const title = await createPage(page)
	await insertBlock(page, 'Text')
	await texts(page).first().fill('Written right before leaving')
	await back(page).click()
	await expect(page).toHaveURL(/\/admin\/pages$/)
	await page.getByTestId('page-row').filter({ hasText: title }).getByRole('link').first().click()
	await expect(texts(page).first()).toHaveText('Written right before leaving')
})

test('leaving with a page that can’t be saved asks instead of dropping the edits', async ({ staffPage: page }) => {
	await createPage(page)
	await insertBlock(page, 'Text')
	await texts(page).first().fill('An hour of work')
	const dialog = page.getByTestId('unsaved-dialog')

	// no title: the API would refuse it
	await page.getByTestId('page-title').fill('')
	await back(page).click()
	await expect(dialog).toContainText('needs a title')
	await expect(page.getByTestId('unsaved-save')).toBeDisabled()
	await page.getByTestId('unsaved-cancel').click()
	await expect(texts(page).first()).toHaveText('An hour of work')

	// the server is unreachable, also for the browser's own Back
	await page.getByTestId('page-title').fill('A title again')
	const block = (route: Parameters<Parameters<Page['route']>[1]>[0]) =>
		route.request().method() === 'PUT' ? route.abort() : route.fallback()
	await page.route('**/api/pages/*', block)
	await back(page).click()
	await expect(dialog).toContainText('will be lost')
	await page.getByTestId('unsaved-save').click()
	await expect(dialog).toBeHidden()
	await expect(texts(page).first()).toHaveText('An hour of work')

	await page.unroute('**/api/pages/*', block)
	await back(page).click()
	await expect(page).toHaveURL(/\/admin\/pages$/)
})
