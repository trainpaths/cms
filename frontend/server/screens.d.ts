/** Slugs of the public site's customer screens (see screens.js). */
export declare const SCREEN_SLUGS: readonly string[]
export function screenIsOn(slug: string, instance: { publicAuth?: boolean; newsletter?: boolean } | null): boolean
