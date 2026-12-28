/** What an external post's settings edit: its card. `heroMediaId` '' = no image. */
export interface ExternalPostContent {
	url: string
	title: string
	description: string
	heroMediaId: string
}

/** The address when it is a complete http(s) one, else null; the API's rule (`ExternalLinks`). */
export function webAddress(value: string): string | null {
	const text = value.trim()
	if (!/^https?:\/\/[^\s/]/i.test(text) || !URL.canParse(text)) return null
	const url = new URL(text)
	return url.username || url.password ? null : url.href
}

/** What the admin shows of a link: its host. */
export function linkHost(url: string): string {
	return URL.canParse(url) ? new URL(url).hostname.replace(/^www\./, '') : url
}
