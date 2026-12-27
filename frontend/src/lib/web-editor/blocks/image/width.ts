/** Image width in percent (1–100). Also reads legacy string values like "70%"; unparsable → 100. */
export function widthPercent(raw: unknown): number {
	const n = typeof raw === 'number' ? raw : parseFloat(String(raw ?? ''))
	if (!Number.isFinite(n) || n <= 0) return 100
	return Math.min(100, Math.round(n))
}
