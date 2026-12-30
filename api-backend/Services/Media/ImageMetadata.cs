using System.Buffers.Binary;

namespace api_backend.Services.Media;

/// <summary>
/// Removes metadata (EXIF with GPS position and camera, XMP, IPTC, texts, embedded previews) from an uploaded file: the
/// original is public. Only the file's structure is rewritten, the image data stays byte for byte. Kept: what decides
/// how the image looks (colour profile, transparency, animation, ...) and the EXIF orientation, in an EXIF block that
/// holds nothing else. What is kept is listed, so unknown kinds of metadata go too.
/// <para>Never throws: a damaged file is cleaned as far as it can be read, the rest is copied.</para>
/// </summary>
public static class ImageMetadata
{
	/// <summary>The cleaned file. GIF, AVIF and unknown types: unchanged.</summary>
	public static byte[] Strip(byte[] data, string contentType) => contentType switch
	{
		"image/jpeg" => StripJpeg(data),
		"image/png" => StripPng(data),
		"image/webp" => StripWebp(data),
		_ => data,
	};

	private const byte JpegStartOfScan = 0xDA;
	private const byte JpegEnd = 0xD9;

	/// <summary>
	/// Everything behind the end marker goes too: phones append further images there (each with its own EXIF) and videos.
	/// </summary>
	private static byte[] StripJpeg(ReadOnlySpan<byte> data)
	{
		var output = new MemoryStream(data.Length);
		output.Write(data[..2]);
		var at = 2;
		var inScan = false;
		var exifSeen = false;
		while (true)
		{
			var marker = NextJpegMarker(data, at);
			// image data; anywhere else decoders skip such bytes
			if (inScan)
				output.Write(data[at..marker]);
			if (marker >= data.Length)
				return output.ToArray();

			var type = data[marker + 1];
			if (type == JpegEnd)
			{
				output.Write(data.Slice(marker, 2));
				return output.ToArray();
			}
			if (type == 0xD8) // no length
			{
				output.Write(data.Slice(marker, 2));
				at = marker + 2;
				continue;
			}

			var rest = data[marker..];
			var length = rest.Length < 4 ? 0 : BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
			var complete = length >= 2 && length + 2 <= rest.Length;
			var segment = complete ? rest[..(length + 2)] : rest;
			var content = segment.Length > 4 ? segment[4..] : [];
			if (type == 0xE1 && content.StartsWith("Exif\0"u8))
			{
				// the first one counts
				if (!exifSeen && OrientationOnly(content) is { } exif)
				{
					output.Write([0xFF, 0xE1, 0, (byte)(exif.Length + 2)]);
					output.Write(exif);
				}
				exifSeen = true;
			}
			else if (IsNeededInJpeg(type, content))
				output.Write(segment);
			if (!complete)
				return output.ToArray();
			inScan = type == JpegStartOfScan;
			at = marker + segment.Length;
		}
	}

	/// <summary>Position of the next marker's (last) 0xFF, or the end of the file. Skips what belongs to image data
	/// and codes no file uses (up to 0xBF: a damaged spot, decoders go on behind it).</summary>
	private static int NextJpegMarker(ReadOnlySpan<byte> data, int at)
	{
		for (; at + 1 < data.Length; at++)
			if (data[at] == 0xFF && data[at + 1] is not (<= 0xBF or 0xFF or (>= 0xD0 and <= 0xD7)))
				return at;
		return data.Length;
	}

	private static bool IsNeededInJpeg(byte type, ReadOnlySpan<byte> content) => type switch
	{
		0xE0 => content.StartsWith("JFIF\0"u8),
		0xE2 => content.StartsWith("ICC_PROFILE\0"u8),
		0xEE => content.StartsWith("Adobe"u8), // how the colours are stored
		(>= 0xE1 and <= 0xEF) or 0xFE => false, // application data, comment
		_ => true,
	};

	/// <summary>Chunks: length, type, data, checksum. Upper-case first letter = needed to decode the image.</summary>
	private static byte[] StripPng(ReadOnlySpan<byte> data)
	{
		var output = new MemoryStream(data.Length);
		output.Write(data[..Math.Min(8, data.Length)]);
		var exifSeen = false;
		for (var at = 8; at < data.Length;)
		{
			var rest = data[at..];
			if (rest.Length < 8)
			{
				output.Write(rest);
				break;
			}
			var length = BinaryPrimitives.ReadUInt32BigEndian(rest);
			var complete = length + 12L <= rest.Length;
			var chunk = complete ? rest[..((int)length + 12)] : rest;
			var type = chunk.Slice(4, 4);
			if (type.SequenceEqual("eXIf"u8))
			{
				if (complete && !exifSeen && OrientationOnly(chunk[8..^4]) is { } exif)
					WritePngChunk(output, type, exif);
				exifSeen = true;
			}
			else if (IsNeededInPng(type))
				output.Write(chunk);
			if (type.SequenceEqual("IEND"u8))
				break;
			at += chunk.Length;
		}
		return output.ToArray();
	}

	private static bool IsNeededInPng(ReadOnlySpan<byte> type) => type[0] is >= (byte)'A' and <= (byte)'Z'
		|| IsListed("tRNS gAMA cHRM sRGB iCCP cICP mDCV mDCv cLLI cLLi sBIT bKGD hIST sPLT pHYs acTL fcTL fdAT"u8, type);

	private static void WritePngChunk(MemoryStream output, ReadOnlySpan<byte> type, byte[] content)
	{
		Span<byte> number = stackalloc byte[4];
		BinaryPrimitives.WriteInt32BigEndian(number, content.Length);
		output.Write(number);
		output.Write(type);
		output.Write(content);
		BinaryPrimitives.WriteUInt32BigEndian(number, PngChecksum([.. type, .. content]));
		output.Write(number);
	}

	private static uint PngChecksum(ReadOnlySpan<byte> data)
	{
		var crc = 0xFFFFFFFFu;
		foreach (var b in data)
		{
			crc ^= b;
			for (var bit = 0; bit < 8; bit++)
				crc = (crc & 1) == 1 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
		}
		return ~crc;
	}

	private const byte WebpExifFlag = 0x08;
	private const byte WebpXmpFlag = 0x04;

	/// <summary>RIFF: file size, then chunks of type, length, data, a zero byte after an odd length.</summary>
	private static byte[] StripWebp(byte[] file)
	{
		if (file.Length < 20)
			return file;
		var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4));
		// bytes behind the image go too
		ReadOnlySpan<byte> data = file.AsSpan(0, (int)Math.Min(file.Length, riffSize + 8L));
		if (data.Length < 20)
			return file; // wrong size, no decoder opens it

		var output = new MemoryStream(data.Length);
		output.Write(data[..12]);
		int? flagsAt = null;
		var exifSeen = false;
		var exifKept = false;
		for (var at = 12; at < data.Length;)
		{
			var rest = data[at..];
			if (rest.Length < 8)
			{
				output.Write(rest);
				break;
			}
			var length = BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]);
			var complete = length + 8L <= rest.Length;
			var chunk = rest[..(int)Math.Min(rest.Length, 8L + length + (length & 1))];
			var type = chunk[..4];
			if (type.SequenceEqual("VP8X"u8) && flagsAt is null && chunk.Length > 8)
			{
				flagsAt = (int)output.Length + 8;
				output.Write(chunk);
			}
			else if (type.SequenceEqual("EXIF"u8))
			{
				// without the flag decoders ignore the chunk, its orientation too
				if (complete && !exifSeen && flagsAt is { } flags && (output.GetBuffer()[flags] & WebpExifFlag) != 0
					&& OrientationOnly(chunk.Slice(8, (int)length)) is { } exif)
				{
					output.Write("EXIF"u8);
					output.Write([(byte)exif.Length, 0, 0, 0]);
					output.Write(exif); // even length
					exifKept = true;
				}
				exifSeen = true;
			}
			else if (IsNeededInWebp(type))
				output.Write(chunk);
			at += chunk.Length;
		}

		var result = output.ToArray();
		if (flagsAt is { } position)
			result[position] &= (byte)~(exifKept ? WebpXmpFlag : WebpXmpFlag | WebpExifFlag);
		// less what was removed: a file that was cut off still says how long it should be
		BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), (uint)(riffSize - (data.Length - result.Length)));
		return result;
	}

	private static bool IsNeededInWebp(ReadOnlySpan<byte> type) =>
		IsListed("VP8  VP8L VP8X ALPH ANIM ANMF ICCP"u8, type);

	/// <param name="types">four letters each, separated by a space</param>
	private static bool IsListed(ReadOnlySpan<byte> types, ReadOnlySpan<byte> type)
	{
		for (var at = 0; at < types.Length; at += 5)
			if (types.Slice(at, 4).SequenceEqual(type))
				return true;
		return false;
	}

	/// <summary>
	/// An EXIF block (TIFF structure) with the orientation of <paramref name="exif"/> as its only entry; null when that is
	/// missing or 1 (upright). Always an even length below 256.
	/// </summary>
	private static byte[]? OrientationOnly(ReadOnlySpan<byte> exif)
	{
		// mandatory in JPEG, wrong elsewhere but written by some tools: stays, so programs read the block as before
		var prefix = exif.StartsWith("Exif\0"u8) && exif.Length >= 6 ? exif[..6] : [];
		if (ReadOrientation(exif[prefix.Length..]) is not { } orientation)
			return null;
		return
		[
			.. prefix,
			.. "MM"u8, 0, 42, 0, 0, 0, 8, // big endian, first directory at 8
			0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, // one entry: orientation, short, count 1
			0, 0, 0, 0, // no further directory
		];
	}

	/// <summary>2-8, or null.</summary>
	private static byte? ReadOrientation(ReadOnlySpan<byte> tiff)
	{
		if (tiff.Length < 8)
			return null;
		var littleEndian = tiff.StartsWith("II"u8);
		if (!littleEndian && !tiff.StartsWith("MM"u8))
			return null;

		var directory = littleEndian
			? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..])
			: BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
		if (directory + 2L > tiff.Length)
			return null;
		var entries = tiff[(int)directory..];
		var count = Short(entries);
		for (var i = 0; i < count && 2 + (i + 1) * 12 <= entries.Length; i++)
		{
			var entry = entries.Slice(2 + i * 12, 12); // tag, type, count (4 bytes), value
			if (Short(entry) == 0x0112)
				return Short(entry[2..]) == 3 && Short(entry[8..]) is >= 2 and <= 8 and var value ? (byte)value : null;
		}
		return null;

		ushort Short(ReadOnlySpan<byte> at) => littleEndian
			? BinaryPrimitives.ReadUInt16LittleEndian(at)
			: BinaryPrimitives.ReadUInt16BigEndian(at);
	}
}
