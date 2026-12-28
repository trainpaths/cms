import type { Locator } from '@playwright/test'
import { test, expect, createPage, insertBlock } from '../../fixtures/staff.fixture'

// what the site's own font and heading rules change; the admin must not leak into the canvas
const SITE_CSS = `
	.site-theme { --font-sans: 'Site Font', serif; }
	@layer base { .site-theme h2 { font-style: italic; letter-spacing: 1px; } }
`

const typography = (el: Locator) =>
	el.evaluate((node) => {
		const s = getComputedStyle(node)
		return [s.fontFamily, s.fontSize, s.fontWeight, s.fontStyle, s.lineHeight, s.letterSpacing, s.color]
	})

test('a heading looks the same on the canvas and on the page, and wraps', async ({ staffPage: page }) => {
	await createPage(page)
	await insertBlock(page, 'Heading')
	const text = 'A heading that is much longer than one line of the column it stands in, so it has to wrap'
	const field = page.getByPlaceholder('Click to add heading...')
	await field.fill(text)
	await page.addStyleTag({ content: SITE_CSS })
	const heading = page.locator('main h2')
	const [edited, input] = [await typography(heading), await typography(field)]
	expect(edited[0]).toContain('Site Font')
	expect(edited[3]).toBe('italic')
	expect(input).toEqual(edited)
	const height = (await heading.boundingBox())!.height

	// Save is disabled while it still runs: wait for the answer
	const saved = page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/api/pages/'))
	await page.keyboard.press('Control+s')
	expect((await saved).ok()).toBe(true)
	await page.goto(`${page.url()}/preview`)
	await page.addStyleTag({ content: SITE_CSS })
	const live = page.locator('article h2')
	await expect(live).toHaveText(text)
	expect(await typography(live)).toEqual(edited)
	expect((await live.boundingBox())!.height).toBeCloseTo(height, 0)
})
