import { test, expect, createPage, insertBlock, rowAction, publish, texts } from '../../fixtures/staff.fixture'

// What the playground adds as an instance (playground/src/, cms.config.json): the extension points a client site uses.

test('instance block: inserted in the editor, server-rendered on the public site', async ({
	staffPage: page,
	request,
}) => {
	await createPage(page)
	const slug = `e2e-${crypto.randomUUID().slice(0, 8)}`
	await page.getByTestId('page-slug').fill(slug)
	await page.getByTestId('page-slug').press('Enter')

	await insertBlock(page, 'Callout')
	await page.getByTestId('callout-input').fill('Instance block text')
	await publish(page)

	// the renderer's SSR bundle carries the instance block (rendered HTML replaces the shell once ready)
	await expect
		.poll(async () => (await (await request.get(`/${slug}`)).text()).includes('Instance block text'), {
			timeout: 15_000,
		})
		.toBe(true)
	const html = await (await request.get(`/${slug}`)).text()
	expect(html).toContain('data-testid="callout"')
	expect(html).toContain('class="site-theme')
})

test('block.json colour list: the callout offers only primary + accent backgrounds', async ({ staffPage: page }) => {
	await createPage(page)
	await insertBlock(page, 'Callout')
	const background = page
		.locator('aside')
		.last()
		.locator('div.border-b', { has: page.getByText('Background Color', { exact: true }) })
	const swatches = background.getByTestId('color-swatch')
	await expect(swatches).toHaveCount(2)
	await expect(swatches.nth(0)).toHaveAttribute('title', 'primary')
	await expect(swatches.nth(1)).toHaveAttribute('title', 'accent')
	await expect(background.getByRole('button', { name: 'None', exact: true })).toBeVisible()
})

test('component override: the playground NotFound wraps the original', async ({ page }) => {
	const response = await page.goto('/no-such-page-instance')
	expect(response?.status()).toBe(404)
	await expect(page.getByText('Page not found')).toBeVisible()
	await expect(page.getByTestId('playground-not-found')).toBeVisible()
})

test('template page: rendered by the instance template, locked in the admin', async ({ staffPage: page }) => {
	await page.goto('/imprint')
	await expect(page.getByRole('heading', { name: 'Imprint', level: 1 })).toBeVisible()
	await expect(page.getByText('Responsible for the content of this website:')).toBeVisible()
	await expect(page.getByTestId('imprint-details')).toBeVisible()

	await page.goto('/admin/pages')
	const row = page.getByTestId('page-row').filter({ hasText: '/imprint' })
	await expect(await rowAction(row, 'page-delete')).toBeDisabled()
	await page.keyboard.press('Escape')

	await (await rowAction(row, 'page-edit')).click()
	await expect(page.getByTestId('page-edit-slug')).toBeDisabled()
	const dialog = page.getByRole('dialog')
	const why = dialog.getByText('Fixed by the site configuration')
	await expect(why).toBeHidden()
	await dialog.getByTestId('info-tip').first().hover()
	await expect(why).toBeVisible()
})

test('template page in the editor: blocks stay editable, slug is fixed', async ({ staffPage: page }) => {
	await page.goto('/admin/pages')
	await page.getByTestId('page-row').filter({ hasText: '/imprint' }).getByRole('link').first().click()
	await expect(page.getByTestId('page-slug')).toBeDisabled()
	// seeded as a plain string: opening it converts nothing
	await expect(texts(page).first()).toHaveText('Responsible for the content of this website:')
	await expect(page.getByTestId('page-save')).toBeDisabled()
})

test('non-editable page: public, linkable in menus, but not in the pages list or the editor', async ({
	staffPage: page,
}) => {
	await page.goto('/changelog')
	await expect(page.getByTestId('changelog')).toBeVisible()

	await page.goto('/admin/menus')
	await page.getByTestId('page-filter-search').fill('changelog')
	await expect(page.getByTestId('menu-picker-page').filter({ hasText: 'Changelog' })).toBeVisible()

	const list = page.waitForResponse((r) => new URL(r.url()).pathname === '/api/pages' && r.ok())
	await page.goto('/admin/pages')
	const pages = (await (await list).json()) as { id: string; slug: string; editable: boolean }[]
	const changelog = pages.find((p) => p.slug === 'changelog')!
	expect(changelog.editable).toBe(false)
	await page.getByTestId('page-filter-search').fill('imprint')
	await expect(page.getByTestId('page-row').filter({ hasText: '/imprint' })).toBeVisible()
	await page.getByTestId('page-filter-search').fill('changelog')
	await expect(page.getByTestId('page-row')).toHaveCount(0)

	await page.goto(`/admin/pages/${changelog.id}`)
	await expect(page).toHaveURL(/\/admin\/pages$/)
})
