import { test, expect, createPage, insertBlock, texts, uploadImage } from '../../fixtures/staff.fixture'
import type { Page } from '@playwright/test'

test.beforeEach(async ({ staffPage: page }) => {
	await createPage(page)
})

const main = (page: Page) => page.locator('main')
const sidebar = (page: Page) => page.locator('aside').last()
const section = (page: Page, title: string) =>
	sidebar(page).locator('div.border-b', { has: page.getByText(title, { exact: true }) })

test.describe('Block editor fixes', () => {
	test('only the drag handle is draggable, not the block', async ({ staffPage: page }) => {
		await insertBlock(page, 'Text')
		await expect(main(page).locator('[draggable="true"]')).toHaveCount(1)
		await expect(page.getByTestId('block-drag-handle')).toHaveAttribute('draggable', 'true')
	})

	test('a text grows with its content, its toolbar stays in reach', async ({ staffPage: page }) => {
		await insertBlock(page, 'Text')
		const text = texts(page).first()
		const before = (await text.boundingBox())!.height
		await text.click()
		for (let i = 0; i < 30; i++) {
			await page.keyboard.type('line')
			await page.keyboard.press('Enter')
		}
		expect((await text.boundingBox())!.height).toBeGreaterThan(before * 10)
		// the block's top is far above the canvas now
		expect((await text.boundingBox())!.y).toBeLessThan(0)
		await expect(page.getByTestId('rich-text-toolbar')).toBeInViewport()
		await main(page).evaluate((el) => el.scrollBy(0, -300))
		await expect(page.getByTestId('rich-text-toolbar')).toBeInViewport()
	})

	test('colours: theme palette only (cms.config.json theme.colors)', async ({ staffPage: page }) => {
		await insertBlock(page, 'Text')
		const textColor = section(page, 'Text Color')
		await expect(textColor.getByTestId('color-swatch')).toHaveCount(5)
		await expect(textColor.locator('input')).toHaveCount(0)
		await textColor.getByRole('button', { name: 'accent', exact: true }).click()
		await expect(texts(page).first()).toHaveCSS('color', 'rgb(245, 158, 11)')
		// headings in the text have a colour of their own otherwise
		await texts(page).first().fill('Title')
		await page.getByTestId('rich-text-style').getByRole('button').first().click()
		await page.getByRole('option', { name: 'Heading 1' }).click()
		await expect(texts(page).first().locator('h2')).toHaveCSS('color', 'rgb(245, 158, 11)')
		await textColor.getByRole('button', { name: 'None', exact: true }).click()
		await expect(texts(page).first()).not.toHaveCSS('color', 'rgb(245, 158, 11)')
	})

	test('card background and text colour apply to the card', async ({ staffPage: page }) => {
		await insertBlock(page, 'Card')
		await section(page, 'Background Color').getByRole('button', { name: 'light', exact: true }).click()
		await section(page, 'Text Color').getByRole('button', { name: 'dark', exact: true }).click()
		const card = main(page).locator('[data-block-id] div.rounded-lg.shadow-xs').first()
		await expect(card).toHaveCSS('background-color', 'rgba(0, 0, 0, 0)')
		await expect(main(page).locator('[data-block-id]').first().locator(':scope > div.rounded-lg')).toHaveCSS(
			'background-color',
			'rgb(243, 244, 246)',
		)
		await expect(page.getByPlaceholder('Click to add title...')).toHaveCSS('color', 'rgb(31, 41, 55)')
	})

	test('image settings in sidebar sync with toolbar; alt comes from the media object', async ({
		staffPage: page,
	}) => {
		await insertBlock(page, 'Image')
		await uploadImage(section(page, 'Image'))
		const img = main(page).locator('figure img')
		await expect(img).toHaveAttribute('src', /^\/api\/public\/media\/[0-9a-f]{32}\.png$/)
		// with an image set: one "Replace" button, the choices behind it
		await expect(section(page, 'Image').getByTestId('media-choose')).toBeHidden()
		await section(page, 'Image').getByTestId('media-replace').click()
		await expect(section(page, 'Image').getByRole('button', { name: 'Upload new' })).toBeVisible()
		await expect(section(page, 'Image').getByTestId('media-choose')).toBeVisible()
		await page.getByTestId('sidebar-tab-block').click()
		await expect(section(page, 'Image').getByTestId('media-choose')).toBeHidden()
		await section(page, 'Image').getByLabel('Width', { exact: true }).fill('50')
		await section(page, 'Image').getByLabel('Width', { exact: true }).press('Enter')
		await expect(main(page).getByLabel('Width', { exact: true })).toHaveValue('50')

		await expect(img).toHaveAttribute('alt', 'image')
		// caption is no longer an alt fallback
		await page.getByPlaceholder('Add caption...').fill('A caption')
		await expect(img).toHaveAttribute('alt', 'image')
		const alt = section(page, 'Image').getByTestId('media-alt')
		await alt.fill('A red rectangle')
		await alt.blur()
		await expect(img).toHaveAttribute('alt', 'A red rectangle')
		await expect(img).toHaveClass(/mx-auto/)

		// the trash button beside "Replace"
		await section(page, 'Image').getByTestId('media-remove').click()
		await expect(img).toHaveCount(0)
		await expect(section(page, 'Image').getByTestId('media-remove')).toHaveCount(0)
	})

	test('Ctrl+Z while typing an alt text or a width undoes the typing, not the last page change', async ({
		staffPage: page,
	}) => {
		await insertBlock(page, 'Image')
		await uploadImage(section(page, 'Image'))
		const img = main(page).locator('figure img')
		await expect(img).toBeVisible()

		const alt = section(page, 'Image').getByTestId('media-alt')
		await alt.click()
		await alt.pressSequentially('x')
		await expect(alt).toHaveValue('x')
		await page.keyboard.press('ControlOrMeta+z')
		await expect(alt).toHaveValue('')
		await expect(img).toBeVisible()

		for (const scope of [section(page, 'Image'), main(page)]) {
			const width = scope.getByLabel('Width', { exact: true })
			await width.click()
			await width.press('End')
			await width.press('Backspace')
			await expect(width).toHaveValue('10')
			await page.keyboard.press('ControlOrMeta+z')
			await expect(width).toHaveValue('100')
			await expect(img).toBeVisible()
		}
	})

	test('list type from sidebar', async ({ staffPage: page }) => {
		await insertBlock(page, 'List')
		// freshly inserted list is selected
		await section(page, 'List type').getByRole('button', { name: 'Numbered' }).click()
		await expect(main(page).locator('select')).toHaveValue('numbered')
		await main(page).locator('.inner-blocks-container').getByRole('button', { name: '+ List Item' }).click()
		await expect(main(page).getByText('1.', { exact: true })).toBeVisible()
	})

	test('link url editable in sidebar', async ({ staffPage: page }) => {
		await insertBlock(page, 'Card')
		await main(page).locator('.inner-blocks-container').getByRole('button', { name: '+ Link' }).click()
		await page.getByPlaceholder('Click to add link...').click()
		await section(page, 'Link').getByPlaceholder('https://...').fill('https://example.com')
		await expect(main(page).locator('input[type="url"]')).toHaveValue('https://example.com')
	})
})
