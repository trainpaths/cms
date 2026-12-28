import { describe, expect, it } from 'vitest'
import { columnSizes, fittedImageAttrs, imageAttrs, shareImage } from './images'

const media = (width: number, height: number, variantWidths: number[]) => ({
	id: 'a',
	url: '/api/public/media/a.jpg',
	alt: '',
	width,
	height,
	variantWidths,
})

describe('imageAttrs', () => {
	it('names the real width of a version above the original', () => {
		expect(imageAttrs(media(1000, 500, [320, 640, 960, 1280]), '50vw')).toEqual({
			src: '/api/public/media/a.jpg',
			srcset:
				'/api/public/media/a-320.webp 320w, /api/public/media/a-640.webp 640w, ' +
				'/api/public/media/a-960.webp 960w, /api/public/media/a-1280.webp 1000w',
			sizes: '50vw',
			width: 1000,
			height: 500,
		})
	})

	it('offers the original when no version reaches its width', () => {
		expect(imageAttrs(media(1000, 500, [320])).srcset).toBe(
			'/api/public/media/a-320.webp 320w, /api/public/media/a.jpg 1000w',
		)
	})

	it('never offers a bigger original than the largest version', () => {
		expect(imageAttrs(media(6000, 4000, [320, 1920])).srcset).not.toContain('a.jpg')
	})

	it('is the plain original without versions or size', () => {
		expect(imageAttrs(media(400, 40, []))).toEqual({ src: '/api/public/media/a.jpg', width: 400, height: 40 })
		expect(imageAttrs({ id: 'a', url: '/a.avif', alt: '' })).toEqual({ src: '/a.avif' })
	})
})

describe('fittedImageAttrs', () => {
	it('is the size the image ends up with, never larger than it is', () => {
		expect(fittedImageAttrs(media(463, 173, [320, 640]), [160, 40])).toMatchObject({
			width: 107,
			height: 40,
			sizes: '107px',
		})
		expect(fittedImageAttrs(media(100, 20, [320]), [160, 40])).toMatchObject({
			width: 100,
			height: 20,
			sizes: '100px',
		})
	})
})

describe('shareImage', () => {
	it('is the largest version up to 1280 px', () => {
		expect(shareImage(media(6000, 3000, [320, 640, 960, 1280, 1920]))).toEqual({
			url: '/api/public/media/a-1280.webp',
			width: 1280,
			height: 640,
		})
		expect(shareImage(media(800, 400, [320, 640, 960]))).toEqual({
			url: '/api/public/media/a-960.webp',
			width: 800,
			height: 400,
		})
		expect(shareImage({ id: 'a', url: '/a.gif', alt: '' })).toEqual({ url: '/a.gif' })
	})
})

describe('columnSizes', () => {
	it('follows the column, the window when its width is unknown', () => {
		expect(columnSizes(768)).toBe('(min-width: 768px) 768px, 100vw')
		expect(columnSizes(768, 0.4, 496)).toBe('(min-width: 768px) 307px, (min-width: 496px) 40vw, 100vw')
		expect(columnSizes(null, 0.5)).toBe('50vw')
	})
})
