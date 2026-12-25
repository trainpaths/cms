/** Schemes a link may have; anything else (`javascript:`, `data:`) runs or shows something instead of leading somewhere. */
const SCHEMES = ['http', 'https', 'mailto', 'tel']

/**
 * An owner's link target for `href`: itself, or '#' when its scheme isn't one for links. Block attributes are free text
 * (the API doesn't know block types), so every view that renders one as a link goes through this.
 */
export function safeHref(url: string): string {
	// browsers ignore control characters and spaces inside or before the scheme
	const compact = [...url].filter((char) => char > ' ').join('')
	const scheme = /^([a-z][a-z0-9+.-]*):/i.exec(compact)?.[1]
	return !scheme || SCHEMES.includes(scheme.toLowerCase()) ? url : '#'
}
