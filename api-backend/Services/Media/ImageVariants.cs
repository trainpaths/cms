using System.Buffers.Binary;
using SkiaSharp;

namespace api_backend.Services.Media;

/// <summary>Pixel size as shown (EXIF orientation applied).</summary>
public readonly record struct ImageSize(int Width, int Height)
{
	public long Pixels => (long)Width * Height;
}

/// <summary>One resized WebP file. <see cref="Step"/> = its entry of <see cref="ImageVariants.Widths"/>.</summary>
public sealed record ImageVariant(int Step, byte[] Data);

/// <summary>
/// Resized WebP versions of an uploaded image (SkiaSharp). Pure image code, no storage or database:
/// <see cref="MediaVariantService"/> does those. Why SkiaSharp: claude-context/ARCHITECTURE.md → Media.
/// </summary>
public static class ImageVariants
{
	/// <summary>Ascending. Fixed, so visitors can't make the server produce other sizes. Also in <c>MediaService.VariantKeyPattern</c>.</summary>
	public static readonly int[] Widths = [320, 640, 960, 1280, 1920];

	/// <summary>Raise when variants have to be made again (other widths, quality...): the background job redoes all media.</summary>
	public const int Version = 1;

	/// <summary>Decoded, a pixel takes 4 bytes: 256 MB at most. Above what 50 MP phone cameras produce.</summary>
	public const long MaxPixels = 64_000_000;

	private const int Quality = 80;

	/// <summary>Reads the header only. Null = not readable (damaged, or a format Skia doesn't decode: AVIF).</summary>
	public static ImageSize? ReadSize(byte[] data)
	{
		using var codec = Open(data);
		return codec is null ? null : SizeOf(codec);
	}

	/// <summary>
	/// Variants up to the original's width, never upscaled: the first step at or above it gets the original's size, so a
	/// big PNG narrower than 1920 px has a full-size WebP too. Files that wouldn't be smaller than the original are left out.
	/// Empty for animations (a resized copy would stand still), GIF, AVIF, damaged files and more than
	/// <see cref="MaxPixels"/>: those are served as uploaded.
	/// </summary>
	public static List<ImageVariant> Create(byte[] data)
	{
		using var codec = Open(data);
		if (codec is null || SizeOf(codec) is not { Pixels: <= MaxPixels } size || !IsStill(codec, data))
			return [];

		// up to and including the first one that holds the whole width
		var steps = Widths.TakeWhile((_, i) => i == 0 || Widths[i - 1] < size.Width).ToList();
		var origin = codec.EncodedOrigin;
		var rotated = IsRotated(origin);

		var current = Decode(codec, Math.Min(steps[^1], size.Width) / (float)size.Width);
		try
		{
			var result = new List<ImageVariant>();
			// largest first: `current` is halved on the way down
			foreach (var step in Enumerable.Reverse(steps))
			{
				if (current is null)
					break;
				var width = Math.Min(step, size.Width);
				var height = Math.Max(1, (int)Math.Round((double)size.Height * width / size.Width));
				// pixels are stored unrotated: scale first, then turn the small image
				var stored = rotated ? new SKSizeI(height, width) : new SKSizeI(width, height);
				while (current is not null && current.Width >= stored.Width * 2 && current.Height >= stored.Height * 2)
					current = Replace(current, Scale(current, new SKSizeI(current.Width / 2, current.Height / 2),
						new SKSamplingOptions(SKFilterMode.Linear)));
				if (current is null)
					break;
				using var scaled = Scale(current, stored, new SKSamplingOptions(SKCubicResampler.Mitchell));
				if (scaled is null)
					break;
				using var upright = Orient(scaled, origin);
				using var pixels = upright.PeekPixels();
				// null: e.g. higher than WebP's 16383 px
				using var encoded = pixels.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossy, Quality));
				if (encoded is not null && encoded.Size < data.Length)
					result.Add(new ImageVariant(step, encoded.ToArray()));
			}
			result.Reverse();
			return result;
		}
		finally
		{
			current?.Dispose();
		}
	}

	private static SKCodec? Open(byte[] data)
	{
		using var skData = SKData.CreateCopy(data);
		return SKCodec.Create(skData);
	}

	private static ImageSize SizeOf(SKCodec codec) => IsRotated(codec.EncodedOrigin)
		? new ImageSize(codec.Info.Height, codec.Info.Width)
		: new ImageSize(codec.Info.Width, codec.Info.Height);

	private static bool IsStill(SKCodec codec, byte[] data) => codec.EncodedFormat switch
	{
		SKEncodedImageFormat.Jpeg => true,
		SKEncodedImageFormat.Webp => codec.FrameCount <= 1,
		SKEncodedImageFormat.Png => !IsAnimatedPng(data), // Skia reports APNG as a plain image
		_ => false,
	};

	/// <summary>APNG: an <c>acTL</c> chunk before the first image data.</summary>
	private static bool IsAnimatedPng(ReadOnlySpan<byte> data)
	{
		for (long at = 8; at + 8 <= data.Length;)
		{
			var length = BinaryPrimitives.ReadUInt32BigEndian(data[(int)at..]);
			var type = data.Slice((int)at + 4, 4);
			if (type.SequenceEqual("acTL"u8))
				return true;
			if (type.SequenceEqual("IDAT"u8))
				return false;
			at += 12L + length; // length, type, data, checksum
		}
		return false;
	}

	/// <summary>sRGB pixels; a JPEG much larger than needed is decoded at a fraction of its size (less memory).</summary>
	private static SKBitmap? Decode(SKCodec codec, float needed)
	{
		var size = codec.Info.Size;
		if (codec.EncodedFormat == SKEncodedImageFormat.Jpeg)
			foreach (var fraction in (float[])[0.5f, 0.25f, 0.125f])
				if (fraction >= needed)
					size = codec.GetScaledDimensions(fraction);
		var bitmap = new SKBitmap(Format(size));
		if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == SKCodecResult.Success)
			return bitmap;
		bitmap.Dispose();
		return null;
	}

	private static SKBitmap? Scale(SKBitmap source, SKSizeI size, SKSamplingOptions sampling) =>
		source.Resize(Format(size), sampling);

	private static SKBitmap? Replace(SKBitmap old, SKBitmap? next)
	{
		old.Dispose();
		return next;
	}

	private static SKImageInfo Format(SKSizeI size) =>
		new(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());

	private static bool IsRotated(SKEncodedOrigin origin) => origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
		or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

	/// <summary>Applies the EXIF orientation. <paramref name="origin"/> names where the stored row 0 / column 0 belong.</summary>
	private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
	{
		var (w, h) = (source.Width, source.Height);
		// x' = a*x + b*y + c, y' = d*x + e*y + f
		SKMatrix? matrix = origin switch
		{
			SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
			SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
			SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
			SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
			SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
			SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
			SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
			_ => null,
		};
		if (matrix is not { } m)
			return source.Copy();
		var target = new SKBitmap(Format(IsRotated(origin) ? new SKSizeI(h, w) : new SKSizeI(w, h)));
		using var canvas = new SKCanvas(target);
		canvas.Clear(SKColors.Transparent);
		canvas.SetMatrix(m);
		using var image = SKImage.FromBitmap(source);
		canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
		canvas.Flush();
		return target;
	}
}
