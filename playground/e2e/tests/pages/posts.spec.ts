import { test, expect, createPage, insertBlock, publish, uploadImage, type Page } from '../../fixtures/staff.fixture'

const unique = () => crypto.randomUUID().slice(0, 8)

const tagsSaved = (page: Page) =>
	page.waitForResponse(
		(r) => /\/api\/pages\/[^/]+$/.test(new URL(r.url()).pathname) && r.request().method() === 'PUT' && r.ok(),
	)

async function slugOf(page: Page) {
	return page.getByTestId('page-slug').inputValue()
}

test('a post: hero, text and tags in the post layout, listed by a posts block filtered by its tag', async ({
	staffPage: page,
	browser,
}) => {
	const title = `E2E Post ${unique()}`
	const tag = `e2e${unique()}`

	await page.goto('/admin/posts')
	// the empty list has a second "+ New Post" in its empty state
	await page.getByRole('button', { name: '+ New Post' }).first().click()
	await page.getByPlaceholder('Post title...').fill(title)
	await page.getByRole('button', { name: 'Create', exact: true }).click()
	await expect(page.getByRole('button', { name: 'Back', exact: true })).toBeVisible()

	// post mode: only text blocks offered, hero above the text
	await expect(page.getByTestId('inserter-block').filter({ hasText: /^Paragraph/ })).toHaveCount(1)
	await expect(page.getByTestId('inserter-block').filter({ hasText: /^Card/ })).toHaveCount(0)
	const hero = page.getByTestId('post-hero-edit')
	await uploadImage(hero)
	await expect(hero.getByTestId('post-hero-image')).toBeVisible()

	await insertBlock(page, 'Paragraph')
	await page.getByPlaceholder('Click to add text...').fill('The first words of the post.')
	await page.getByTestId('sidebar-tab-page').click()
	const saved = tagsSaved(page)
	await page.getByTestId('page-tags').getByTestId('tag-text').fill(tag)
	await page.getByTestId('page-tags').getByTestId('tag-text').press('Enter')
	await saved
	await publish(page)
	const postSlug = await slugOf(page)

	// lists: the posts list has it, the pages list doesn't
	await page.getByRole('button', { name: 'Back', exact: true }).click()
	await expect(page).toHaveURL(/\/admin\/posts$/)
	await expect(page.getByTestId('page-row').filter({ hasText: title })).toHaveCount(1)
	await page.goto('/admin/pages')
	await expect(page.getByTestId('page-row').filter({ hasText: title })).toHaveCount(0)

	const visitor = await (await browser.newContext()).newPage()
	await visitor.goto(`/${postSlug}`)
	const post = visitor.getByTestId('post')
	await expect(post.getByRole('heading', { name: title })).toBeVisible()
	await expect(post.getByTestId('post-hero')).toBeVisible()
	await expect(post.getByTestId('post-tag')).toHaveText([tag])
	await expect(post.getByText('The first words of the post.')).toBeVisible()

	// a page with a posts block for the tag: one card, linking to the post
	await createPage(page)
	await insertBlock(page, 'Posts')
	await page.getByTestId('posts-tags').fill(tag)
	await page.getByTestId('posts-tags').press('Tab')
	await expect(page.getByTestId('posts-card').filter({ hasText: title })).toHaveCount(1)
	await publish(page)
	await page.getByTestId('sidebar-tab-page').click()
	const listSlug = await slugOf(page)

	await visitor.goto(`/${listSlug}`)
	const card = visitor.getByTestId('posts-card')
	await expect(card).toHaveCount(1)
	await expect(card).toContainText('The first words of the post.')
	await card.click()
	await expect(visitor).toHaveURL(new RegExp(`/${postSlug}$`))
	await expect(visitor.getByTestId('post').getByRole('heading', { name: title })).toBeVisible()
})
