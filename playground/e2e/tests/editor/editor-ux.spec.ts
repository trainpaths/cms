import { test, expect, createPage, insertBlock, texts, uploadImage } from '../../fixtures/staff.fixture'
import type { Page } from '@playwright/test'

test.beforeEach(async ({ staffPage: page }) => {
	await createPage(page)
})

const main = (page: Page) => page.locator('main')
const inserter = (page: Page, title: string) =>
	page.getByTestId('inserter-block').filter({ hasText: new RegExp(`^${title}`) })
const settings = (page: Page) => page.locator('aside').last()

test.describe('Editor UX', () => {
	test('dragging a block from the sidebar creates it at the drop spot', async ({ staffPage: page }) => {
		await insertBlock(page, 'Heading')
		await inserter(page, 'Text').dragTo(main(page).locator('[data-block-id]').first(), {
			targetPosition: { x: 40, y: 4 },
		})
		const blocks = main(page).locator('[data-block-id]')
		await expect(blocks).toHaveCount(2)
		// upper half of the heading → lands before it
		await expect(blocks.first().getByTestId('rich-text-content')).toBeVisible()
	})

	test('Ctrl+S saves the page, also while typing in a field', async ({ staffPage: page }) => {
		await insertBlock(page, 'Text')
		const save = page.getByTestId('page-save')
		await texts(page).first().fill('Saved by shortcut')
		await expect(save).toBeEnabled()
		// sooner than the autosave (2 s): it must be the shortcut's
		const sent = page.waitForRequest((r) => r.method() === 'PUT' && r.url().includes('/api/pages/'), {
			timeout: 1500,
		})
		await page.keyboard.press('ControlOrMeta+s')
		// Save is disabled while saving too: a reload then would cut the request off
		expect((await (await sent).response())?.ok()).toBe(true)
		await expect(save).toBeDisabled()
		await page.reload()
		await expect(texts(page).first()).toHaveText('Saved by shortcut')
	})

	test('dragging onto an empty page creates the first block', async ({ staffPage: page }) => {
		await inserter(page, 'Heading').dragTo(main(page).getByText('Start adding blocks from the sidebar'))
		await expect(main(page).locator('[data-block-id]')).toHaveCount(1)
		await expect(main(page).getByPlaceholder('Click to add heading...')).toBeVisible()
	})

	test('dropping anywhere below the last block appends at the bottom', async ({ staffPage: page }) => {
		await insertBlock(page, 'Heading')
		await page.keyboard.press('Escape')
		const box = (await main(page).boundingBox())!
		await inserter(page, 'Text').dragTo(main(page), {
			targetPosition: { x: box.width / 2, y: box.height - 20 },
		})
		const blocks = main(page).locator('[data-block-id]')
		await expect(blocks).toHaveCount(2)
		await expect(blocks.last().getByTestId('rich-text-content')).toBeVisible()
	})

	test('the first block can move down one spot', async ({ staffPage: page }) => {
		await insertBlock(page, 'Heading')
		await insertBlock(page, 'Text')
		const blocks = main(page).locator('[data-block-id]')
		// right edge: the selected text's toolbar covers the rest of the heading
		const width = (await blocks.first().boundingBox())!.width
		await blocks.first().hover({ position: { x: width - 20, y: 12 } })
		const handle = (await blocks.first().getByTestId('block-drag-handle').boundingBox())!
		const second = (await blocks.nth(1).boundingBox())!
		// gradual path: a one-step jump leaves the hover-only toolbar before Chromium starts the drag
		await page.mouse.move(handle.x + 8, handle.y + 8)
		await page.mouse.down()
		// lower half of the text → after it
		await page.mouse.move(handle.x + 8, second.y + second.height - 4, { steps: 10 })
		await page.mouse.up()
		await expect(blocks.first().getByTestId('rich-text-content')).toBeVisible()
		await expect(blocks.last().getByPlaceholder('Click to add heading...')).toBeVisible()
	})

	test('drop indicator does not shift the blocks', async ({ staffPage: page }) => {
		await insertBlock(page, 'Heading')
		await insertBlock(page, 'Text')
		await page.keyboard.press('Escape')
		const second = main(page).locator('[data-block-id]').nth(1)
		const before = (await second.boundingBox())!.y
		await inserter(page, 'List').hover()
		await page.mouse.down()
		await second.hover({ position: { x: 40, y: 4 } })
		await second.hover({ position: { x: 44, y: 6 } })
		await expect(page.getByTestId('drop-indicator')).toHaveCount(1)
		expect((await second.boundingBox())!.y).toBe(before)
		await page.mouse.up()
	})

	test('drop indicator is a 4px line with 3px space each side', async ({ staffPage: page }) => {
		await insertBlock(page, 'Heading')
		await insertBlock(page, 'Text')
		await page.keyboard.press('Escape')
		const second = main(page).locator('[data-block-id]').nth(1)
		await inserter(page, 'List').hover()
		await page.mouse.down()
		await second.hover({ position: { x: 40, y: 4 } })
		await second.hover({ position: { x: 44, y: 6 } })
		const line = page.getByTestId('drop-indicator')
		await expect(line).toHaveCSS('height', '4px')
		const slot = (await line.locator('..').boundingBox())!
		const box = (await line.boundingBox())!
		expect(box.y - slot.y).toBe(3)
		expect(slot.y + slot.height - (box.y + box.height)).toBe(3)
		await page.mouse.up()
	})

	test('wrapper adds no padding; the card has no inner border', async ({ staffPage: page }) => {
		await insertBlock(page, 'Card')
		const wrapper = main(page).locator('[data-block-id]').first()
		const card = wrapper.locator('.rounded-lg.shadow-xs').first()
		const outer = (await wrapper.boundingBox())!
		const inner = (await card.boundingBox())!
		expect(inner.x).toBe(outer.x)
		expect(inner.width).toBe(outer.width)
		await expect(card).toHaveCSS('border-top-width', '0px')
	})

	test('no drop indicator over a container that rejects the block', async ({ staffPage: page }) => {
		await insertBlock(page, 'Card')
		const cardContent = main(page).locator('.inner-blocks-container')

		await inserter(page, 'Text').hover()
		await page.mouse.down()
		await cardContent.hover({ position: { x: 20, y: 30 } })
		await cardContent.hover({ position: { x: 24, y: 34 } })
		await expect(page.getByTestId('drop-indicator')).toHaveCount(0)
		await page.mouse.up()
		await expect(texts(page)).toHaveCount(0)
	})

	test('click-insert scrolls the new block into view', async ({ staffPage: page }) => {
		for (let i = 0; i < 12; i++) await insertBlock(page, 'Heading')
		await page.keyboard.press('Escape') // deselect → append at the end
		expect(await main(page).evaluate((el) => el.scrollHeight > el.clientHeight)).toBe(true)
		await main(page).evaluate((el) => el.scrollTo(0, 0))
		await insertBlock(page, 'Text')
		await expect(texts(page)).toBeInViewport()
	})

	test('heading level in the sidebar', async ({ staffPage: page }) => {
		await insertBlock(page, 'Heading')
		await settings(page).getByRole('button', { name: 'H1', exact: true }).click()
		await expect(page.getByPlaceholder('Click to add heading...')).toHaveClass(/text-4xl/)
	})

	test('image width is a percent number', async ({ staffPage: page }) => {
		await insertBlock(page, 'Image')
		await uploadImage(main(page))
		await expect(main(page).locator('figure img')).toBeVisible()
		const width = main(page).getByLabel('Width', { exact: true })
		await expect(width).toHaveAttribute('type', 'number')
		await expect(width).toHaveValue('100')
		await width.fill('40')
		await width.press('Enter')
		await expect(main(page).locator('figure img')).toHaveAttribute('style', /width: 40%/)
		await expect(settings(page).getByLabel('Width slider')).toHaveValue('40')
	})
})
