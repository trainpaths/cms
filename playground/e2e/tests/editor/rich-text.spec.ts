import {
	test,
	expect,
	createPage,
	editLanguage,
	insertBlock,
	publish,
	texts,
	type Page,
} from '../../fixtures/staff.fixture'

const main = (page: Page) => page.locator('main')
const text = (page: Page) => texts(page).first()

/** A new page with one empty Text block. */
async function createTextPage(page: Page) {
	await createPage(page)
	await insertBlock(page, 'Text')
	await expect(text(page)).toBeVisible()
}

async function choose(page: Page, dropdown: 'rich-text-style' | 'rich-text-align', option: string) {
	await page.getByTestId(dropdown).getByRole('button').first().click()
	await page.getByTestId(dropdown).getByRole('option', { name: option }).click()
}

/** Selects the `length` characters before the cursor. */
async function selectBack(page: Page, length: number) {
	for (let i = 0; i < length; i++) await page.keyboard.press('Shift+ArrowLeft')
}

test('a text with every format, published, looks the same on the public site', async ({ staffPage: page, browser }) => {
	await createTextPage(page)
	await text(page).click()
	await page.keyboard.type('Main point')
	await choose(page, 'rich-text-style', 'Heading 1')
	await choose(page, 'rich-text-align', 'Align center')
	await page.keyboard.press('Enter')
	await choose(page, 'rich-text-align', 'Align left')
	await page.keyboard.type('Plain ')
	await page.keyboard.press('Control+b')
	await page.keyboard.type('bold')
	await page.keyboard.press('Control+b')
	await page.keyboard.type(' ')
	await page.getByTestId('rich-text-italic').click()
	await page.keyboard.type('italic')
	await page.getByTestId('rich-text-italic').click()
	await page.keyboard.type(' ')
	await page.keyboard.press('Control+u')
	await page.keyboard.type('under')
	await page.keyboard.press('Control+u')
	await page.keyboard.type(' see more')
	await selectBack(page, 4)
	await page.getByTestId('rich-text-link').click()
	await page.getByTestId('rich-text-link-input').fill('javascript:alert(1)')
	await page.getByTestId('rich-text-link-apply').click()
	await expect(main(page).getByRole('alert')).toBeVisible()
	await page.getByTestId('rich-text-link-input').fill('example.com/more')
	await page.getByTestId('rich-text-link-input').press('Enter')
	await expect(text(page)).toBeFocused()
	// a selected word is not replaced by the divider: it goes below the paragraph
	await selectBack(page, 3)
	await page.getByTestId('rich-text-divider').click()
	await page.keyboard.type('After the line')
	await choose(page, 'rich-text-style', 'Heading 3')
	await publish(page)
	await page.getByTestId('sidebar-tab-page').click()
	const slug = await page.getByTestId('page-slug').inputValue()

	const visitor = await (await browser.newContext()).newPage()
	const scripts: Promise<string>[] = []
	visitor.on('response', (r) => {
		if (r.request().resourceType() === 'script') scripts.push(r.text())
	})
	await visitor.goto(`/${slug}`, { waitUntil: 'networkidle' })
	const published = visitor.getByTestId('rich-text')
	await expect(published.locator('h2')).toHaveText('Main point')
	await expect(published.locator('h2')).toHaveCSS('text-align', 'center')
	const paragraph = published.locator('p').first()
	await expect(paragraph).toHaveText('Plain bold italic under see more')
	await expect(paragraph.locator('strong')).toHaveText('bold')
	await expect(paragraph.locator('em')).toHaveText('italic')
	await expect(paragraph.locator('u')).toHaveText('under')
	await expect(paragraph.locator('a')).toHaveText('more')
	await expect(paragraph.locator('a')).toHaveAttribute('href', 'https://example.com/more')
	await expect(paragraph.locator('a')).toHaveAttribute('target', '_blank')
	await expect(published.locator('hr')).toHaveCount(1)
	await expect(published.locator('h4')).toHaveText('After the line')
	// the editor never reaches visitors
	expect((await Promise.all(scripts)).filter((source) => source.includes('ProseMirror'))).toHaveLength(0)

	// reopening it is no change either
	await page.reload()
	await expect(text(page).locator('h2')).toHaveText('Main point')
	await expect(page.getByTestId('page-save')).toBeDisabled()
	await expect(page.getByTestId('page-publish')).toBeDisabled()
})

test('keys in the text are its own, for the page all its typing is one undo step', async ({ staffPage: page }) => {
	await createTextPage(page)
	await insertBlock(page, 'Heading')
	const heading = page.getByPlaceholder('Click to add heading...')
	await heading.fill('A block')

	// focusing the text selects its block; left edge: the heading's toolbar covers the middle
	await text(page).click({ position: { x: 20, y: 24 } })
	await expect(page.getByTestId('rich-text-toolbar')).toBeVisible()
	await page.keyboard.type('one two')
	for (const key of ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Backspace', 'Delete'])
		await page.keyboard.press(key)
	await expect(page.locator('main [data-block-id]')).toHaveCount(2)
	await expect(page.getByTestId('rich-text-toolbar')).toBeVisible()
	await expect(text(page)).toHaveText('one tw')

	await page.keyboard.press('Control+z')
	await expect(text(page)).not.toHaveText('one tw')
	await expect(heading).toHaveValue('A block')
	await page.keyboard.press('Control+Shift+z')
	await expect(text(page)).toHaveText('one tw')

	await page.keyboard.press('Control+s')
	await expect(page.getByTestId('page-save')).toBeDisabled()

	await page.getByTitle('Undo (Ctrl+Z)').click()
	await expect(text(page)).toHaveText('')
	await expect(heading).toHaveValue('A block')
	await page.getByTitle('Redo (Ctrl+Shift+Z)').click()
	await expect(text(page)).toHaveText('one tw')
})

test('pasted text keeps the formats the field knows', async ({ staffPage: page }) => {
	await createTextPage(page)
	await text(page).click()
	await text(page).evaluate((element) => {
		const data = new DataTransfer()
		data.setData(
			'text/html',
			'<b style="font-weight:normal"><h1 style="color:red">Title</h1><h2>Part</h2>' +
				'<p style="font-family:Comic Sans MS;text-align:right"><span style="color:#f00">Some <b>bold</b> and ' +
				'<a href="https://example.com" class="x" target="_blank">a link</a> <a href="javascript:alert(1)">bad</a></span></p>' +
				'<ul><li>First</li><li>Second</li></ul></b>',
		)
		element.dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }))
	})
	await expect(text(page).locator('h2')).toHaveText('Title')
	await expect(text(page).locator('h3')).toHaveText('Part')
	await expect(text(page).locator('strong')).toHaveText('bold')
	await expect(text(page).locator('a')).toHaveCount(1)
	await expect(text(page).locator('p').first()).toHaveCSS('text-align', 'right')
	await expect(text(page).locator('p')).toHaveText(['Some bold and a link bad', 'First', 'Second'])
	await expect(text(page).locator('ul, span, [style*="color"], [style*="font"]')).toHaveCount(0)
})

// DeepL is stubbed like in deepl.spec.ts: upper-cases the text, leaves tags alone
test('the text is translated per language, by DeepL with its formats', async ({ staffPage: page }) => {
	await page.route('**/api/public/instance', async (route) => {
		const response = await route.fetch()
		await route.fulfill({ response, json: { ...(await response.json()), machineTranslation: true } })
	})
	const formats: (string | undefined)[] = []
	await page.route('**/api/translate', async (route) => {
		const { texts, format } = route.request().postDataJSON() as { texts: string[]; format?: string }
		formats.push(format)
		await route.fulfill({
			json: {
				texts: texts.map((t) => t.replace(/<[^>]*>|[^<]+/g, (m) => (m.startsWith('<') ? m : m.toUpperCase()))),
			},
		})
	})
	await createTextPage(page) // full page load: reads the stubbed config
	await text(page).click()
	await page.keyboard.type('Tom & ')
	await page.keyboard.press('Control+b')
	await page.keyboard.type('Jerry')

	await editLanguage(page, 'Deutsch')
	await expect(text(page)).toHaveText('')
	await expect(text(page).locator('p')).toHaveAttribute('data-placeholder', 'Tom & Jerry')
	await page.getByTestId('sidebar-tab-page').click()
	await page.getByTestId('deepl-missing').click()
	await expect(text(page)).toHaveText('TOM & JERRY')
	await expect(text(page).locator('strong')).toHaveText('JERRY')
	expect(formats.sort()).toEqual(['html', undefined])

	// the default changes: the translation is marked outdated
	await editLanguage(page, 'English')
	await text(page).click()
	await page.keyboard.press('Control+End')
	await page.keyboard.type('!')
	await editLanguage(page, 'Deutsch')
	await expect(page.locator('main [data-outdated]')).toHaveCount(1)
})
