import {
	CONFIG_FIELD_TYPES,
	type ConfigEntryValue,
	type ConfigFieldType,
	type ConfigGroupDef,
} from '../../lib/web-editor'
import { emptyAddress } from '../../lib/siteConfig'

// What a site config entry is: one of its group's presets ("LinkedIn", "Email") or, where the group allows custom
// entries, a plain type ("Text", "Link"). One select covers both.

export type EntryChoice = `preset:${string}` | `type:${ConfigFieldType}`

export interface EntryChoiceOption {
	value: EntryChoice
	label: string
	disabled?: boolean
}

export const presetOf = (group: ConfigGroupDef, key: string) => group.presets.find((p) => p.key === key)

/**
 * The choices of an entry whose current one is `current`. `usedKeys`: keys of the group's other entries (a preset
 * exists once per group). `names`: shown names of presets and types. `own`: key of the preset the entry was before.
 */
export function entryChoices(
	group: ConfigGroupDef,
	current: EntryChoice,
	usedKeys: string[],
	names: { preset: (key: string, label: string) => string; type: (type: ConfigFieldType) => string },
	own?: string,
): EntryChoiceOption[] {
	const presets = group.presets.map((p) => ({
		value: `preset:${p.key}` as const,
		label: names.preset(p.key, p.label),
		disabled: usedKeys.includes(p.key),
	}))
	if (!group.allowCustom) return presets
	const all: EntryChoiceOption[] = [
		...presets.filter((p) => !p.disabled),
		...CONFIG_FIELD_TYPES.map((type) => ({ value: `type:${type}` as const, label: names.type(type) })),
	]
	// preset "Phone" and type "Phone" look the same, show one. Not the preset by default: a custom "Fax" set to Phone
	// must not become the entry code finds as `phone`. Its own preset: Email → Text → Email stays the email entry
	const rank = ({ value }: EntryChoiceOption) =>
		value === current ? 0 : value === `preset:${own}` ? 1 : value.startsWith('type:') ? 2 : 3
	return all.filter((option) => !all.some((other) => other.label === option.label && rank(other) < rank(option)))
}

/** Turns `entry` into `choice`, keeping its value and its title. `name`: shown name of the preset it is now, if any. */
export function applyChoice(entry: ConfigEntryValue, group: ConfigGroupDef, choice: EntryChoice, name?: string) {
	const custom = name === undefined
	const target = choice.slice(choice.indexOf(':') + 1)
	if (choice.startsWith('preset:')) {
		// a custom entry's key is its title
		if (custom) entry.title = entry.key.trim() || null
		entry.key = target
		setType(entry, presetOf(group, target)!.type)
	} else {
		if (!custom) entry.key = entry.title?.trim() || name
		entry.title = null
		setType(entry, target as ConfigFieldType)
	}
}

function setType(entry: ConfigEntryValue, type: ConfigFieldType) {
	entry.type = type
	entry.address = type === 'address' ? (entry.address ?? emptyAddress()) : null
	if (type === 'address') entry.value = ''
}
