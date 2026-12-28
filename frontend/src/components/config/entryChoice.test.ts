import { describe, expect, it } from 'vitest'
import type { ConfigEntryValue, ConfigGroupDef } from '../../lib/web-editor'
import { applyChoice, entryChoices } from './entryChoice'

const names = {
	preset: (_key: string, label: string) => label,
	type: (type: string) => type[0]!.toUpperCase() + type.slice(1),
}
const contact: ConfigGroupDef = {
	key: 'contact',
	label: 'Contact',
	presets: [
		{ key: 'phone', label: 'Phone', type: 'phone' },
		{ key: 'email', label: 'Email', type: 'email' },
	],
	defaults: [],
	required: [],
	allowCustom: true,
}
const socials: ConfigGroupDef = {
	...contact,
	key: 'socials',
	presets: [
		{ key: 'instagram', label: 'Instagram', type: 'link' },
		{ key: 'linkedin', label: 'LinkedIn', type: 'link' },
	],
	allowCustom: false,
}
const entry = (e: Partial<ConfigEntryValue>): ConfigEntryValue => ({
	id: 'e',
	key: '',
	type: 'text',
	value: '',
	address: null,
	title: null,
	...e,
})

describe('entryChoices', () => {
	it('offers free presets named unlike any type to a custom entry', () => {
		const values = entryChoices({ ...socials, allowCustom: true }, 'type:text', ['instagram'], names).map(
			(o) => o.value,
		)
		expect(values).toEqual([
			'preset:linkedin',
			'type:text',
			'type:email',
			'type:phone',
			'type:link',
			'type:address',
		])
	})

	it('offers only the presets without custom entries, used ones disabled', () => {
		expect(entryChoices(socials, 'preset:linkedin', ['instagram'], names)).toEqual([
			{ value: 'preset:instagram', label: 'Instagram', disabled: true },
			{ value: 'preset:linkedin', label: 'LinkedIn', disabled: false },
		])
	})

	it('offers free presets and types with custom entries, each name once', () => {
		const values = (current: Parameters<typeof entryChoices>[1], used: string[], own?: string) =>
			entryChoices(contact, current, used, names, own).map((o) => o.value)
		expect(values('preset:email', ['phone'])).toEqual([
			'preset:email',
			'type:text',
			'type:phone',
			'type:link',
			'type:address',
		])
		// a custom entry set to phone stays custom while the phone preset is free
		const types = ['type:text', 'type:email', 'type:phone', 'type:link', 'type:address']
		expect(values('type:text', [])).toEqual(types)
		// was the email preset: goes back to it, unless another entry took it
		expect(values('type:text', [], 'email')).toEqual([
			'preset:email',
			'type:text',
			'type:phone',
			'type:link',
			'type:address',
		])
		expect(values('type:text', ['email'], 'email')).toEqual(types)
	})
})

describe('applyChoice', () => {
	it('switches the platform, keeping link and own title', () => {
		const e = entry({ key: 'instagram', type: 'link', value: 'https://x.test', title: 'Follow us' })
		applyChoice(e, socials, 'preset:linkedin', 'Instagram')
		expect(e).toMatchObject({ key: 'linkedin', type: 'link', value: 'https://x.test', title: 'Follow us' })
	})

	it('turns a preset into a custom entry named by its title, and back', () => {
		const e = entry({ key: 'email', type: 'email', value: 'a@b.test' })
		applyChoice(e, contact, 'type:text', 'Email')
		expect(e).toMatchObject({ key: 'Email', type: 'text', value: 'a@b.test', title: null })
		e.key = 'Write us'
		applyChoice(e, contact, 'preset:email')
		expect(e).toMatchObject({ key: 'email', type: 'email', value: 'a@b.test', title: 'Write us' })
	})

	it('gives an address entry its parts', () => {
		const e = entry({ key: 'Office', value: 'x' })
		applyChoice(e, contact, 'type:address')
		expect(e).toMatchObject({ type: 'address', value: '', address: { street: '', city: '' } })
	})
})
