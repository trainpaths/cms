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
