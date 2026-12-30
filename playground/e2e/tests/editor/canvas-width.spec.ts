import type { Page } from '@playwright/test'
import { test, expect, createPage, createPost, insertBlock } from '../../fixtures/staff.fixture'

// an instance with `editor.canvasWidth` (the playground has none)
test.beforeEach(async ({ staffPage: page }) => {
	await page.route('**/api/public/instance', async (route) => {
		const response = await route.fetch()
		await route.fulfill({ response, json: { ...(await response.json()), editorCanvasWidth: 1280 } })
	})
	await page.setViewportSize({ width: 1920, height: 900 })
})

const canvas = (page: Page) => page.getByTestId('editor-canvas-column')

for (const [kind, create] of [
	['page', createPage],
	['post', createPost],
] as const) {
	test(`blocks of a ${kind} get the column of its public layout, not the whole canvas`, async ({
		staffPage: page,
	}) => {
		await create(page)
		await insertBlock(page, 'Heading')
		await page.getByPlaceholder('Click to add heading...').fill('As wide as live')
		const block = page.locator('main [data-block-id]').last()
		// max-w-3xl minus px-24 on each side (PageContent, PostContent)
		await expect.poll(async () => Math.round((await block.boundingBox())!.width)).toBe(720)
		const [box, area] = [(await block.boundingBox())!, (await canvas(page).boundingBox())!]
		expect(area.width).toBeGreaterThan(1280)
		expect(box.x - area.x).toBeCloseTo(area.x + area.width - box.x - box.width, 0)

		// Save is disabled while it still runs: wait for the answer
		const saved = page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/api/pages/'))
		await page.keyboard.press('Control+s')
		expect((await saved).ok()).toBe(true)
		await page.goto(`${page.url()}/preview`)
		const live = page.locator('article .rounded-lg').filter({ hasText: 'As wide as live' })
		expect(Math.round((await live.boundingBox())!.width)).toBe(720)
	})
}
