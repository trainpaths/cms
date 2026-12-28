import type { Locator, Page } from '@playwright/test'
import { test, expect, createPage, insertBlock } from '../../fixtures/staff.fixture'

const main = (page: Page) => page.locator('main')
const blocks = (page: Page) => main(page).locator('[data-block-id]')
/** The selected block's toolbar (the only one with a formatting toolbar in it). */
const toolbar = (page: Page) =>
	page
		.getByTestId('block-drag-handle')
		.locator('..')
		.filter({ has: page.getByTestId('rich-text-toolbar') })

async function edges(locator: Locator) {
	const { x, y, width, height } = (await locator.boundingBox())!
	return { left: x, top: y, right: x + width, bottom: y + height, width }
}

/** What the canvas shows, without its scrollbar. */
async function canvas(page: Page) {
	const { left, top, bottom } = await edges(main(page))
	return { left, top, bottom, right: left + (await main(page).evaluate((el) => el.clientWidth)) }
}

const rightEdgeShare = async (page: Page) => {
	const [block, bar] = [await edges(blocks(page).first()), await edges(toolbar(page))]
	return (bar.right - block.left) / block.width
}

async function expectInCanvas(page: Page, locator: Locator) {
	const [box, area] = [await edges(locator), await canvas(page)]
	expect(box.left).toBeGreaterThanOrEqual(area.left - 1)
	expect(box.right).toBeLessThanOrEqual(area.right + 1)
	expect(box.top).toBeGreaterThanOrEqual(area.top - 1)
	expect(box.bottom).toBeLessThanOrEqual(area.bottom + 1)
	expect(await main(page).evaluate((el) => el.scrollWidth - el.clientWidth)).toBe(0)
}

test.beforeEach(async ({ staffPage: page }) => {
	await page.setViewportSize({ width: 1600, height: 900 })
	await createPage(page)
	await insertBlock(page, 'Text')
	await expect(toolbar(page)).toBeVisible()
})

test('toolbar ends at 70% of a wide block', async ({ staffPage: page }) => {
	await expect.poll(() => rightEdgeShare(page)).toBeCloseTo(0.7, 2)
	await expectInCanvas(page, toolbar(page))
})

test('toolbar stays on the canvas over narrow blocks, at either side', async ({ staffPage: page }) => {
	// 70% of this block has no room for the toolbar on its left
	await page.setViewportSize({ width: 1100, height: 800 })
	// pushed to the right only until it fits
	await expect.poll(async () => (await edges(toolbar(page))).left - (await canvas(page)).left).toBeCloseTo(0, 0)
	expect(await rightEdgeShare(page)).toBeGreaterThan(0.75)
	await expectInCanvas(page, toolbar(page))

	// a column's width: wraps, still inside
	for (const margin of ['0', '0 0 0 auto']) {
		await page.keyboard.press('Escape')
		await blocks(page)
			.first()
			.evaluate((el, value) => Object.assign(el.style, { width: '120px', margin: value }), margin)
		await blocks(page).first().dispatchEvent('click')
		await expect(toolbar(page)).toBeVisible()
		await expect.poll(async () => (await edges(toolbar(page))).width).toBeLessThan(200)
		await expect(async () => expectInCanvas(page, toolbar(page))).toPass()
	}
})

for (const [name, width, height] of [
	['wide', 1600, 900],
	['narrow', 1100, 800],
	['phone', 340, 700],
] as const) {
	test(`toolbar menus open inside the canvas: ${name} window`, async ({ staffPage: page }) => {
		await page.setViewportSize({ width, height })
		// phones show one sidebar at a time, over the whole canvas
		if (name === 'phone') {
			await expect(page.getByTestId('sidebar-close-right')).toHaveCount(0)
			await page.getByTestId('sidebar-close-left').click()
		}
		for (const id of ['rich-text-style', 'rich-text-align']) {
			const button = page.getByTestId(id).getByRole('button').first()
			await button.click()
			const menu = page.getByTestId(id).getByRole('listbox')
			await expectInCanvas(page, menu)
			// no room on the right: aligned to the button's right edge
			if (name === 'phone' && id === 'rich-text-align')
				expect((await edges(menu)).right).toBeCloseTo((await edges(button)).right, 0)
			await button.click()
			await expect(menu).toHaveCount(0)
		}
	})
}

test('a toolbar menu opens upwards at the bottom of the canvas', async ({ staffPage: page }) => {
	await blocks(page)
		.first()
		.evaluate((el) => (el.style.marginTop = '700px'))
	await main(page).evaluate((el) => (el.scrollTop = 0))
	const button = page.getByTestId('rich-text-style').getByRole('button').first()
	await expect.poll(async () => (await edges(button)).top).toBeGreaterThan(700)
	await button.click()
	const menu = page.getByRole('listbox')
	expect((await edges(menu)).bottom).toBeLessThanOrEqual((await edges(button)).top)
	await expectInCanvas(page, menu)
})
