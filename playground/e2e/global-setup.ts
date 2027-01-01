import { chromium, request, type FullConfig } from '@playwright/test'
import { staffCredentials } from './fixtures/staff.fixture'
import { apiLogin } from './fixtures/two-factor'

export default async function globalSetup(config: FullConfig) {
	const baseURL = config.projects[0].use.baseURL || 'http://localhost:5173'

	const browser = await chromium.launch()
	const page = await browser.newPage()

	try {
		const response = await page.goto(baseURL, { timeout: 5000 })
		if (!response?.ok()) {
			throw new Error(`Frontend not accessible at ${baseURL}`)
		}
	} catch (error) {
		throw new Error(
			`E2E tests require full stack running.\n` +
				`Run at the repo root: pnpm docker:up\n` +
				`Original error: ${error}`,
		)
	} finally {
		await browser.close()
	}

	// the super admin's authenticator app, before the first spec logs in
	if (staffCredentials.email && staffCredentials.password) {
		const api = await request.newContext()
		await apiLogin(api, staffCredentials.email, staffCredentials.password)
		await api.dispose()
	}
}
