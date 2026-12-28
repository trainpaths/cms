import { test, expect, createPage } from '../../fixtures/staff.fixture'

test('a block description opens over the canvas and closes with Escape', async ({ staffPage: page }) => {
	await createPage(page)
	const sidebar = page.locator('aside').first()
	const tip = page.locator('[role=tooltip]', { hasText: 'Paragraphs and headings with bold' })
	await expect(tip).toBeHidden()
	const icon = sidebar.locator('div', { has: tip }).last().getByTestId('info-tip')
	await icon.hover()
	await expect(tip).toBeVisible()
	await page.mouse.move(700, 400)
	await expect(tip).toBeHidden()
	await icon.focus()
	await expect(tip).toBeVisible()
	await page.keyboard.press('Escape')
	await expect(tip).toBeHidden()
})
