import type { Page } from '@playwright/test'
import { test, expect, createPage, insertBlock, publish, uploadImage } from '../../fixtures/staff.fixture'

const unique = () => crypto.randomUUID().slice(0, 8)

test('an external post: created and edited in a modal, a card that leads to the other website, no page', async ({
	staffPage: page,
	browser,
}) => {
	const [tag, title] = [`ext${unique()}`, `External ${unique()}`]
	const link = 'https://external.example/article?a=1&b=2'
	await page.goto('/admin/posts')
	await page.getByTestId('external-post-new').click()
	const dialog = page.getByTestId('external-post-dialog')
	const save = dialog.getByTestId('page-edit-save')
	await expect(dialog.getByTestId('page-edit-slug')).toHaveCount(0)

	await dialog.getByTestId('external-post-title').fill(title)
	await dialog.getByTestId('external-post-url').fill('external.example')
	await expect(dialog.getByText('Enter the whole address')).toBeVisible()
	await expect(save).toBeDisabled()
	await dialog.getByTestId('external-post-url').fill(link)
	await dialog.getByTestId('external-post-description').fill('Read it over there.')
	await uploadImage(dialog)
	await expect(dialog.getByTestId('external-post-image')).toBeVisible()
	await dialog.getByTestId('tag-text').fill(tag)
	await dialog.getByTestId('tag-text').press('Enter')
	await save.click()
	await expect(dialog).toHaveCount(0)

	const row = page.getByTestId('page-row').filter({ hasText: title })
	await expect(row.getByText('Published')).toBeVisible()
	await expect(row.getByTestId('page-row-external')).toBeVisible()
	await expect(row).toContainText('external.example')
	await expect(row.getByTestId('page-view')).toHaveAttribute('href', link)

	const status = (name: string) => page.getByTestId(`page-filter-status-${name}`)
	const trigger = page.getByTestId('page-filter-status')
	const box = await trigger.boundingBox()
	await trigger.click()
	await status('external').uncheck()
	await expect(row).toHaveCount(0)
	// longer label, same place and size
	await expect(trigger).toHaveText('Published, Not published')
	expect(await trigger.boundingBox()).toEqual(box)
	await status('external').check()
	await status('published').uncheck()
	await expect(row).toHaveCount(0)
	await status('draft').uncheck()
	await expect(row).toBeVisible()
	await page.keyboard.press('Escape')

	// a click opens the settings, not the editor; saved changes of a published one are live
	await row.getByText(title).click()
	await expect(dialog.getByTestId('external-post-url')).toHaveValue(link)
	await expect(dialog.getByTestId('external-post-description')).toHaveValue('Read it over there.')
	await expect(dialog.getByTestId('external-post-image')).toBeVisible()
	await expect(page).toHaveURL(/\/admin\/posts$/)
	await dialog.getByTestId('external-post-title').fill(`${title} (new)`)
	const response = page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/api/pages/'))
	await save.click()
	const { id, slug, hasUnpublishedChanges } = await (await response).json()
	expect(hasUnpublishedChanges).toBe(false)
	// leaves the title's address to a page
	expect(slug).toMatch(/^external-/)

	// the editor sends a direct link back to the list
	await page.goto(`/admin/pages/${id}`)
	await expect(page).toHaveURL(/\/admin\/posts$/)

	await createPage(page)
	await insertBlock(page, 'Posts')
	await page.getByTestId('posts-tags').fill(tag)
	await page.getByTestId('posts-tags').press('Tab')
	await publish(page)
	await page.getByTestId('sidebar-tab-page').click()
	const listSlug = await page.getByTestId('page-slug').inputValue()

	const visitor = await (await browser.newContext()).newPage()
	await visitor.goto(`/${listSlug}`)
	const card = visitor.getByTestId('posts-card')
	await expect(card).toHaveCount(1)
	await expect(card).toContainText(`${title} (new)`)
	await expect(card).toContainText('Read it over there.')
	await expect(card).toHaveAttribute('href', link)
	await expect(card).toHaveAttribute('target', '_blank')
	expect((await visitor.request.get(`/api/public/pages/${slug}`)).status()).toBe(404)
})

test('the modal shows what is stored now, not what the list had: an edit keeps a change made elsewhere', async ({
	staffPage: page,
}) => {
	const title = `Elsewhere ${unique()}`
	const row = (tab: Page) => tab.getByTestId('page-row').filter({ hasText: title })
	const dialog = (tab: Page) => tab.getByTestId('external-post-dialog')
	const save = async (tab: Page) => {
		await dialog(tab).getByTestId('page-edit-save').click()
		await expect(dialog(tab)).toHaveCount(0)
	}
	await page.goto('/admin/posts')
	await page.getByTestId('external-post-new').click()
	await dialog(page).getByTestId('external-post-title').fill(title)
	await dialog(page).getByTestId('external-post-url').fill('https://external.example/')
	await save(page)
	await expect(row(page).getByText('Published')).toBeVisible()

	const other = await page.context().newPage()
	await other.goto('/admin/posts')
	await row(other).getByText(title).click()
	await dialog(other).getByTestId('page-edit-published').uncheck()
	await save(other)
	await expect(row(other).getByText('Draft')).toBeVisible()

	await row(page).getByText(title).click()
	await expect(dialog(page).getByTestId('page-edit-published')).not.toBeChecked()
	await dialog(page).getByTestId('external-post-description').fill('Still a draft')
	await save(page)
	await expect(row(page).getByText('Draft')).toBeVisible()
})
