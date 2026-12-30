using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace api_backend.Tests;

/// <summary>Real image files for media tests.</summary>
public static class TestImages
{
	/// <summary>Two frames, 400x40.</summary>
	public static readonly byte[] AnimatedWebp = Convert.FromBase64String(
		"UklGRoIBAABXRUJQVlA4WAoAAAACAAAAjwEAJwAAQU5JTQYAAAAAAAAAAABBTk1GqgAAAAAAAAAAAI8BACcAAGQAAAJWUDggkgAAAFAKAJ0BKpABKAA+" +
		"bTaaSaQjIqEgaACADYlpbt/wL0C8AfoBI+00B+AAK5InoapefZ1S8+zql59nVLz0KxbGmNqbj7eKxbGmNqbj7eKxbGmNqbj7eKxbGmNqa0AA/vCiL//5" +
		"BcsLrka///ID/kB/yA//j8WkvQPfdQi6hF1CLqEXUIuoRdQi6hF1CLqEXS/ECAAAQU5NRqQAAAAAAAAAAACPAQAnAABkAAAAVlA4IIwAAAB0CQCdASqQ" +
		"ASgAPm00k0mCBgAA2JaW7f8C9AvAH6ASPtNAAqbyb+ajzKohMu9s8Ey72zwUxcssu6KEIQhCEIQhCEIQhCEIQhCEIQhCEIQhCEIQg1AA/vkmL//5Af/5" +
		"Af/5Af/yA//4hd7IZj8N6UTGecB/koAXgtfelExnnAf5KAF4LX3pRMZ5v/oAAA==");

	/// <summary>Noise: compresses badly as PNG, so every variant is smaller than the original.</summary>
	public static byte[] Photo(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
	{
		using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
		new Random(1).NextBytes(bitmap.GetPixelSpan());
		return Encode(bitmap, format);
	}

	/// <summary>Quadrants red | green over blue | white, noise-free. As stored in the file, before any EXIF orientation.</summary>
	public static byte[] Quadrants(int width, int height, SKEncodedImageFormat format)
	{
		using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
		using (var canvas = new SKCanvas(bitmap))
		{
			var (x, y) = (width / 2f, height / 2f);
			canvas.Clear(SKColors.White);
			canvas.DrawRect(0, 0, x, y, new SKPaint { Color = SKColors.Red });
			canvas.DrawRect(x, 0, x, y, new SKPaint { Color = SKColors.Lime });
			canvas.DrawRect(0, y, x, y, new SKPaint { Color = SKColors.Blue });
		}
		return Encode(bitmap, format, 100);
	}

	/// <summary>Transparent, with a half-transparent red noise square in the middle.</summary>
	public static byte[] TransparentPng(int size)
	{
		using var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul));
		var random = new Random(1);
		for (var y = size / 4; y < size * 3 / 4; y++)
			for (var x = size / 4; x < size * 3 / 4; x++)
				bitmap.SetPixel(x, y, new SKColor((byte)random.Next(200, 256), 0, 0, 128));
		return Encode(bitmap, SKEncodedImageFormat.Png);
	}

	/// <summary>Adds an EXIF block that only holds the orientation (1-8).</summary>
	public static byte[] WithOrientation(byte[] jpeg, byte orientation)
	{
		byte[] exif =
		[
			0xFF, 0xE1, 0, 34, .. "Exif"u8, 0, 0,
			.. "MM"u8, 0, 42, 0, 0, 0, 8, // big endian, first directory at 8
			0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, // one entry: orientation, short, count 1
			0, 0, 0, 0,
		];
		return [.. jpeg[..2], .. exif, .. jpeg[2..]];
	}

	/// <summary>Text in every block <see cref="WithMetadata"/> adds: must not be left in a cleaned file.</summary>
	public const string Secret = "SECRET-47.3769N";

	/// <summary>
	/// Adds what cameras and editors write: EXIF (orientation, a camera name, GPS), XMP, IPTC and texts, plus data behind
	/// the end of the image. JPEG, PNG, lossy or lossless WebP. The colour profile block isn't a valid profile.
	/// </summary>
	public static byte[] WithMetadata(byte[] image, byte orientation, bool littleEndian = false)
	{
		var exif = Exif(orientation, littleEndian);
		var secret = Encoding.ASCII.GetBytes(Secret);
		if (image[0] == 0xFF)
			return
			[
				.. image[..2],
				.. Segment(0xE1, [.. "Exif\0\0"u8, .. exif]),
				.. Segment(0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. secret]),
				.. Segment(0xED, [.. "Photoshop 3.0\0"u8, .. secret]),
				.. Segment(0xE2, [.. "MPF\0"u8, .. secret]),
				.. Segment(0xFE, secret),
				.. image[2..],
				.. image[..2], .. Segment(0xE1, [.. "Exif\0\0"u8, .. exif]), .. image[2..], // a phone's second image
			];
		if (image[0] == 0x89)
			return
			[
				.. image[..33],
				.. Chunk("eXIf"u8, exif),
				.. Chunk("tEXt"u8, [.. "Comment\0"u8, .. secret]),
				.. Chunk("zTXt"u8, [.. "Raw profile type iptc\0\0"u8, .. secret]),
				.. Chunk("iTXt"u8, [.. "XML:com.adobe.xmp\0\0\0\0\0"u8, .. secret]),
				.. Chunk("tIME"u8, [7, 234, 1, 1, 0, 0, 0]),
				.. image[33..],
				.. secret,
			];

		// Skia writes the header chunk (VP8X) that says which others exist: add EXIF and XMP
		byte[] chunks =
		[
			.. image[8..20], (byte)(image[20] | 0x08 | 0x04), .. image[21..],
			.. RiffChunk("EXIF"u8, exif), .. RiffChunk("XMP "u8, secret), .. RiffChunk("TEXT"u8, secret),
		];
		return [.. RiffChunk("RIFF"u8, chunks), .. secret];
	}

	/// <summary>The same WebP without the header chunk: just the image, as most tools write it.</summary>
	public static byte[] AsSimpleWebp(byte[] webp) => [.. RiffChunk("RIFF"u8, [.. "WEBP"u8, .. webp[webp.AsSpan().IndexOf("VP8 "u8)..]])];

	/// <summary>Adds a block for an ICC colour profile, in the place each format wants it.</summary>
	public static byte[] WithColourProfile(byte[] image, byte[] profile) => image[0] switch
	{
		0xFF => [.. image[..2], .. Segment(0xE2, [.. "ICC_PROFILE\0"u8, 1, 1, .. profile]), .. image[2..]],
		0x89 => [.. image[..33], .. Chunk("iCCP"u8, profile), .. image[33..]],
		_ => RiffChunk("RIFF"u8,
			[.. image[8..20], (byte)(image[20] | 0x20), .. image[21..30], .. RiffChunk("ICCP"u8, profile), .. image[30..]]),
	};

	private static byte[] Exif(byte orientation, bool littleEndian)
	{
		var secret = Encoding.ASCII.GetBytes(Secret);
		var gpsAt = 8 + 2 + 3 * 12 + 4;
		return
		[
			.. littleEndian ? "II"u8 : "MM"u8, .. Number(42, 2), .. Number(8, 4),
			.. Number(3, 2),
			.. Entry(0x0110, 2, secret.Length, gpsAt + 18), // camera
			.. Number(0x0112, 2), .. Number(3, 2), .. Number(1, 4), .. Number(orientation, 2), 0, 0,
			.. Entry(0x8825, 4, 1, gpsAt),
			.. Number(0, 4),
			.. Number(1, 2), .. Entry(0x001D, 2, secret.Length, gpsAt + 18), .. Number(0, 4), // GPS directory
			.. secret, 0,
		];

		byte[] Entry(int tag, int type, int count, int value) =>
			[.. Number(tag, 2), .. Number(type, 2), .. Number(count, 4), .. Number(value, 4)];

		byte[] Number(int value, int size)
		{
			var bytes = new byte[4];
			if (littleEndian)
				BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
			else
				BinaryPrimitives.WriteInt32BigEndian(bytes, value);
			return littleEndian ? bytes[..size] : bytes[^size..];
		}
	}

	private static byte[] Segment(byte marker, byte[] content) =>
		[0xFF, marker, (byte)((content.Length + 2) >> 8), (byte)(content.Length + 2), .. content];

	private static byte[] RiffChunk(ReadOnlySpan<byte> type, byte[] content)
	{
		var length = new byte[4];
		BinaryPrimitives.WriteInt32LittleEndian(length, content.Length);
		return [.. type, .. length, .. content, .. new byte[content.Length % 2]];
	}

	/// <summary>Marks a PNG as animated (APNG) by adding its control chunk.</summary>
	public static byte[] AsAnimatedPng(byte[] png)
	{
		const int afterHeader = 8 + 25;
		return [.. png[..afterHeader], .. Chunk("acTL"u8, [0, 0, 0, 2, 0, 0, 0, 0]), .. png[afterHeader..]];
	}

	/// <summary>A tiny file that says it is a <paramref name="width"/> x <paramref name="height"/> PNG.</summary>
	public static byte[] PngBomb(int width, int height)
	{
		var header = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian(header, width);
		BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
		(header[8], header[9]) = (8, 6); // 8 bit RGBA
		return
		[
			0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
			.. Chunk("IHDR"u8, header), .. Chunk("IDAT"u8, [0x78, 0x9C, 0x03, 0, 0, 0, 0, 1]), .. Chunk("IEND"u8, []),
		];
	}

	public static (int Width, int Height, SKEncodedImageFormat Format) Describe(byte[] data)
	{
		using var codec = SKCodec.Create(new MemoryStream(data));
		return (codec.Info.Width, codec.Info.Height, codec.EncodedFormat);
	}

	private static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format, int quality = 90)
	{
		using var data = bitmap.Encode(format, quality);
		return data.ToArray();
	}

	private static byte[] Chunk(ReadOnlySpan<byte> type, byte[] data)
	{
		var chunk = new byte[12 + data.Length];
		BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
		type.CopyTo(chunk.AsSpan(4));
		data.CopyTo(chunk, 8);
		BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Crc(chunk.AsSpan(4, 4 + data.Length)));
		return chunk;
	}

	private static uint Crc(ReadOnlySpan<byte> data)
	{
		var crc = 0xFFFFFFFFu;
		foreach (var b in data)
		{
			crc ^= b;
			for (var i = 0; i < 8; i++)
				crc = (crc & 1) == 1 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
		}
		return ~crc;
	}
}
