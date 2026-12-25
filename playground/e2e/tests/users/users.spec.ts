import type { Browser, Locator, Page } from '@playwright/test'
import { test, expect, staffCredentials } from '../../fixtures/staff.fixture'
import { registerCustomer, uniqueEmail } from '../../fixtures/test-utils'

const TEMPORARY = 'temporary-password'
const OWN = 'my-own-password'

async function openUsers(page: Page) {
	await page.goto('/admin/profile?tab=users')
	await expect(page.getByTestId('customer-list')).toBeVisible()
}

function row(page: Page, kind: 'staff' | 'customer', email: string): Locator {
	return page.getByTestId(`${kind}-row`).filter({ hasText: email })
}

async function act(target: Locator, action: string) {
	await target.getByTestId('user-actions').click()
	await target.getByTestId(action).click()
}

async function login(page: Page, email: string, password: string) {
	await page.goto('/admin/login')
	await page.getByPlaceholder('Email').fill(email)
	await page.getByPlaceholder('Password').fill(password)
	await page.getByRole('button', { name: /^Log in$/ }).click()
}

/** A page of its own session (the `staffPage` one stays signed in). */
async function freshPage(browser: Browser, baseURL?: string) {
	return (await browser.newContext({ baseURL })).newPage()
}

async function createAdmin(page: Page, email: string) {
	await page.getByTestId('staff-new').click()
	await page.getByTestId('staff-email').fill(email)
	await page.getByTestId('user-password').fill(TEMPORARY)
	await page.getByTestId('staff-save').click()
	await expect(page.getByTestId('staff-dialog')).toBeHidden()
	await expect(row(page, 'staff', email)).toContainText('Temporary password')
}

test('a new admin replaces the temporary password, then sees and blocks customers only', async ({
	staffPage: page,
	browser,
	baseURL,
}) => {
	const adminEmail = uniqueEmail('admin')
	const customerEmail = uniqueEmail('customer')
	await registerCustomer(await freshPage(browser, baseURL), customerEmail, { password: OWN })
	await page.goto('/admin/profile')
	await page.getByRole('tab', { name: 'Users' }).click()
	await expect(page).toHaveURL(/tab=users/)
	await createAdmin(page, adminEmail)

	const admin = await freshPage(browser, baseURL)
	await login(admin, adminEmail, TEMPORARY)
	await expect(admin.getByTestId('password-change-required')).toBeVisible()
	// no way around it
	await admin.goto('/admin/pages')
	await expect(admin).toHaveURL(/\/admin\/change-password/)
	await admin.getByPlaceholder('Current password').fill(TEMPORARY)
	await admin.getByPlaceholder('New password (min 12 characters)').fill(OWN)
	await admin.getByPlaceholder('Confirm new password').fill(OWN)
	await admin.getByRole('button', { name: 'Change Password' }).click()
	await expect(admin).toHaveURL(/\/admin\/login/)
	await login(admin, adminEmail, OWN)
	await expect(admin.getByRole('heading', { name: 'Dashboard' })).toBeVisible()

	await openUsers(admin)
	await expect(admin.getByTestId('staff-list')).toHaveCount(0)
	await expect(admin.getByRole('tab', { name: 'Backups' })).toHaveCount(0)
	await admin.getByTestId('customer-search').fill(customerEmail)
	await expect(admin.getByTestId('customer-row')).toHaveCount(1)
	const customer = row(admin, 'customer', customerEmail)
	await customer.getByTestId('user-actions').click()
	await expect(customer.getByTestId('user-delete')).toHaveCount(0)
	await customer.getByTestId('user-block').click()
	await admin.getByTestId('confirm-ok').click()
	await expect(customer).toContainText('Blocked')

	const visitor = await freshPage(browser, baseURL)
	await visitor.goto('/login')
	await visitor.getByPlaceholder('Email').fill(customerEmail)
	await visitor.getByPlaceholder('Password').fill(OWN)
	await visitor.getByRole('button', { name: /^Log in$/ }).click()
	await expect(visitor.getByText('Invalid credentials.')).toBeVisible()

	// the super admin deletes both
	await openUsers(page)
	await page.getByTestId('customer-search').fill(customerEmail)
	await expect(page.getByTestId('customer-row')).toHaveCount(1)
	await act(row(page, 'customer', customerEmail), 'user-delete')
	await page.getByTestId('confirm-ok').click()
	await expect(row(page, 'customer', customerEmail)).toHaveCount(0)
	await act(row(page, 'staff', adminEmail), 'user-delete')
	await page.getByTestId('confirm-ok').click()
	await expect(row(page, 'staff', adminEmail)).toHaveCount(0)
})

test('a super admin edits, blocks and resets an admin, but not themselves', async ({
	staffPage: page,
	browser,
	baseURL,
}) => {
	const email = uniqueEmail('managed')
	await openUsers(page)
	await createAdmin(page, email)
	const admin = row(page, 'staff', email)

	await act(admin, 'user-edit')
	await page.getByTestId('staff-name').fill('Managed Admin')
	await page.getByTestId('staff-role').selectOption('super_admin')
	await page.getByTestId('staff-save').click()
	await expect(admin).toContainText('Managed Admin')
	await expect(admin).toContainText('Super admin')

	await act(admin, 'user-block')
	await page.getByTestId('confirm-ok').click()
	await expect(admin).toContainText('Blocked')
	const other = await freshPage(browser, baseURL)
	await login(other, email, TEMPORARY)
	await expect(other.getByText('Invalid credentials.')).toBeVisible()
	await act(admin, 'user-unblock')
	await expect(admin).not.toContainText('Blocked')

	await act(admin, 'user-set-password')
	await page.getByTestId('user-password-generate').click()
	const generated = await page.getByTestId('user-password').inputValue()
	expect(generated.length).toBeGreaterThanOrEqual(8)
	await page.getByTestId('password-save').click()
	await expect(page.getByTestId('password-dialog')).toBeHidden()
	await login(other, email, generated)
	await expect(other.getByTestId('password-change-required')).toBeVisible()

	const self = row(page, 'staff', staffCredentials.email)
	await expect(self).toContainText('You')
	await self.getByTestId('user-actions').click()
	await expect(self.getByTestId('user-block')).toBeDisabled()
	await expect(self.getByTestId('user-set-password')).toBeDisabled()
	await expect(self.getByTestId('user-delete')).toBeDisabled()
	await page.keyboard.press('Escape')

	await act(admin, 'user-delete')
	await page.getByTestId('confirm-ok').click()
	await expect(admin).toHaveCount(0)
})
