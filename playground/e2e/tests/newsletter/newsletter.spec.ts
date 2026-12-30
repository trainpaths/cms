import { readFile } from 'node:fs/promises'
import { test, expect, createPage, insertBlock, publish } from '../../fixtures/staff.fixture'
import { uniqueEmail } from '../../fixtures/test-utils'

/**
 * On in the playground's cms.config.json. The stack has no mail server: what is sent is covered by the API's
 * NewsletterTests.
 */
test.describe('Newsletter', () => {
	test('owner writes, orders and deletes emails of the series', async ({ staffPage: page }) => {
		await page.getByRole('link', { name: 'Newsletter' }).click()
		const admin = page.getByTestId('newsletter-admin')
		const emails = admin.getByTestId('newsletter-email')
		await expect(admin.getByTestId('newsletter-subscribers')).toBeVisible()
		const before = await emails.count()

		const [first, second] = [
			`First ${crypto.randomUUID().slice(0, 8)}`,
			`Second ${crypto.randomUUID().slice(0, 8)}`,
		]
		for (const subject of [first, second]) {
			await admin.getByTestId('newsletter-add').click()
			const form = admin.getByTestId('newsletter-email-form')
			await expect(form.getByTestId('newsletter-email-save')).toBeDisabled()
			await form.getByTestId('newsletter-subject').fill(subject)
			// written inside the email as it will look
			await form.locator('table').getByTestId('rich-text-content').fill(`Text of ${subject}`)
			await expect(form.getByRole('link', { name: 'Unsubscribe' })).toBeVisible()
			await form.getByTestId('newsletter-email-save').click()
			await expect(emails.last()).toContainText(`Text of ${subject}`)
		}

		await emails.last().getByTestId('newsletter-up').click()
		await expect(emails.nth(before)).toContainText(second)
		await page.reload()
		await expect(emails.nth(before)).toContainText(second)
		await expect(emails.nth(before + 1)).toContainText(first)

		await emails.last().getByTestId('newsletter-edit').click()
		await admin.getByTestId('newsletter-subject').fill(`${first} edited`)
		await admin.getByTestId('newsletter-email-save').click()
		await expect(emails.last()).toContainText(`${first} edited`)

		for (let left = before + 2; left > before; left--) {
			await emails.last().getByTestId('newsletter-delete').click()
			await page.getByTestId('confirm-ok').click()
			await expect(emails).toHaveCount(left - 1)
		}
	})

	test('leaving with an unsaved email asks first', async ({ staffPage: page }) => {
		await page.goto('/admin/newsletter')
		await page.getByTestId('newsletter-add').click()
		const leave = () => page.getByRole('navigation').getByRole('link', { name: 'Pages', exact: true }).click()

		await page.getByTestId('newsletter-subject').fill('Half an email')
		await leave()
		await expect(page.getByTestId('unsaved-dialog')).toContainText('needs a subject and a text')
		await expect(page.getByTestId('unsaved-save')).toBeDisabled()
		await page.getByTestId('unsaved-cancel').click()
		await expect(page.getByTestId('newsletter-subject')).toHaveValue('Half an email')

		await leave()
		await page.getByTestId('unsaved-discard').click()
		await expect(page).toHaveURL(/\/admin\/pages$/)
	})

	test('visitor signs up with the block, owner finds, exports and removes the address', async ({
		staffPage: page,
	}) => {
		const title = await createPage(page)
		await insertBlock(page, 'Newsletter signup')
		await page.getByTestId('newsletter-title').fill('Tips every week')
		await publish(page)
		const slug = title.toLowerCase().replace(/[^a-z0-9]+/g, '-')

		await page.goto(`/${slug}`)
		await expect(page.getByRole('heading', { name: 'Tips every week' })).toBeVisible()
		await page.getByTestId('newsletter-email').fill('nobody')
		await page.getByTestId('newsletter-submit').click()
		await expect(page.getByTestId('newsletter-error')).toBeVisible()
		const email = uniqueEmail('reader')
		await page.getByTestId('newsletter-email').fill(email)
		await page.getByTestId('newsletter-submit').click()
		await expect(page.getByTestId('newsletter-done')).toHaveText('Thank you! You are subscribed.')

		await page.goto('/admin/newsletter')
		await page.getByTestId('newsletter-search').fill(email)
		const row = page.getByTestId('newsletter-subscriber')
		await expect(row).toHaveCount(1)
		await expect(row).toContainText(email)

		const pending = page.waitForEvent('download')
		await page.getByTestId('newsletter-export').click()
		const download = await pending
		expect(download.suggestedFilename()).toMatch(/^newsletter-subscribers-\d{4}-\d\d-\d\d\.csv$/)
		expect(await readFile(await download.path(), 'utf8')).toContain(`\n${email},`)

		await row.getByTestId('newsletter-subscriber-delete').click()
		await page.getByTestId('confirm-ok').click()
		await expect(row).toHaveCount(0)
	})

	test('a confirm link that fails to load can be tried again', async ({ page }) => {
		await page.route('**/api/public/newsletter/confirm', (route) => route.abort(), { times: 1 })
		await page.goto('/newsletter-confirm?token=unknown')
		await page.getByTestId('newsletter-confirm-retry').click()
		await expect(page.getByTestId('newsletter-confirm')).toContainText('no longer valid')
	})

	test('an unsubscribe link asks first, in the page’s language', async ({ page }) => {
		await page.goto('/de/newsletter-unsubscribe?token=unknown')
		await expect(page.getByRole('heading', { name: 'Vom Newsletter abmelden' })).toBeVisible()
		await page.getByTestId('newsletter-unsubscribe').click()
		await expect(page.getByTestId('newsletter-unsubscribed')).toContainText('nicht mehr gültig')
	})
})
