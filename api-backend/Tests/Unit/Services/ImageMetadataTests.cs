using System.Buffers.Binary;
using System.Text;
using api_backend.Services.Media;
using AwesomeAssertions;
using SkiaSharp;

namespace api_backend.Tests.Unit.Services;

public class ImageMetadataTests
{
	public static readonly TheoryData<SKEncodedImageFormat> Formats =
		[SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Png, SKEncodedImageFormat.Webp];

	[Theory]
	[MemberData(nameof(Formats))]
	public void Strip_RemovesEverythingButTheOrientation(SKEncodedImageFormat format)
	{
		var photo = TestImages.WithMetadata(TestImages.Photo(300, 200, format), orientation: 6);
		Text(photo).Should().Contain(TestImages.Secret);

		var clean = Strip(photo, format);

		Text(clean).Should().NotContain(TestImages.Secret);
		Orientation(clean).Should().Be(6);
		Pixels(clean).Should().Equal(Pixels(photo));
		// nothing left to remove, not even behind the image
		Strip(clean, format).Should().Equal(clean);
	}

	[Theory]
	[MemberData(nameof(Formats))]
	public void Strip_UprightPhoto_IsTheImageAlone(SKEncodedImageFormat format)
	{
		var image = TestImages.Photo(300, 200, format);
		// WebP: sizes and flags in its headers too
		Strip(TestImages.WithMetadata(image, orientation: 1), format).Should().Equal(image);
	}

	[Fact]
	public void Strip_SimpleWebp_LosesChunksDecodersIgnore()
	{
		var image = TestImages.AsSimpleWebp(TestImages.Photo(300, 200, SKEncodedImageFormat.Webp));
		Strip(image, SKEncodedImageFormat.Webp).Should().Equal(image);

		byte[] withText = [.. image, .. "EXIF"u8, 4, 0, 0, 0, .. "text"u8];
		BinaryPrimitives.WriteInt32LittleEndian(withText.AsSpan(4), withText.Length - 8);
		Strip(withText, SKEncodedImageFormat.Webp).Should().Equal(image);
	}

	[Theory]
	[MemberData(nameof(Formats))]
	public void Strip_WithoutMetadata_ChangesNothing(SKEncodedImageFormat format)
	{
		var image = TestImages.Photo(300, 200, format);
		Strip(image, format).Should().Equal(image);
	}

	[Theory]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(8)]
	public void Strip_KeepsTheOrientation_InBothByteOrders(byte orientation)
	{
		var jpeg = TestImages.Quadrants(80, 40, SKEncodedImageFormat.Jpeg);
		foreach (var littleEndian in (bool[])[false, true])
		{
			var photo = TestImages.WithMetadata(jpeg, orientation, littleEndian);
			var clean = Strip(photo, SKEncodedImageFormat.Jpeg);
			Orientation(clean).Should().Be(orientation);
			ImageVariants.ReadSize(clean).Should().Be(ImageVariants.ReadSize(photo));
		}
	}

	[Theory]
	[MemberData(nameof(Formats))]
	public void Strip_KeepsTheColourProfile(SKEncodedImageFormat format)
	{
		var image = TestImages.WithColourProfile(TestImages.Photo(30, 20, format), Encoding.ASCII.GetBytes("a colour profile"));
		Strip(TestImages.WithMetadata(image, orientation: 1), format).Should().Equal(image);
	}

	[Fact]
	public void Strip_KeepsAnimationsAndTransparency()
	{
		var animation = TestImages.WithMetadata(TestImages.AnimatedWebp, orientation: 1);
		Strip(animation, SKEncodedImageFormat.Webp).Should().Equal(TestImages.AnimatedWebp);
		var apng = TestImages.AsAnimatedPng(TestImages.TransparentPng(20));
		Strip(TestImages.WithMetadata(apng, orientation: 1), SKEncodedImageFormat.Png).Should().Equal(apng);
	}

	[Theory]
	[MemberData(nameof(Formats))]
	public void Strip_DamagedFile_NeverThrows(SKEncodedImageFormat format)
	{
		var photo = TestImages.WithMetadata(TestImages.Photo(20, 10, format), orientation: 6);
		for (var length = 3; length < photo.Length; length++)
			Strip(photo[..length], format);

		var random = new Random(1);
		for (var i = 0; i < 20_000; i++)
		{
			var damaged = photo.ToArray();
			for (var n = random.Next(1, 5); n > 0; n--)
				damaged[random.Next(4, damaged.Length)] = (byte)random.Next(256);
			Strip(damaged, format);
		}
	}

	[Fact]
	public void Strip_CutOffFile_KeepsWhatIsThere()
	{
		// browsers show the upper part of such a photo
		var jpeg = TestImages.Photo(300, 200, SKEncodedImageFormat.Jpeg);
		var half = jpeg[..(jpeg.Length / 2)];
		Strip(half, SKEncodedImageFormat.Jpeg).Should().Equal(half);
		var png = TestImages.Photo(300, 200)[..5000];
		Strip(png, SKEncodedImageFormat.Png).Should().Equal(png);
	}

	[Theory]
	[InlineData(0x01)]
	[InlineData(0x40)]
	[InlineData(0xBF)]
	public void Strip_DamagedJpegScan_LosesNothing(byte code)
	{
		// no marker, just a broken spot: decoders go on behind it
		var jpeg = TestImages.Photo(300, 200, SKEncodedImageFormat.Jpeg);
		(jpeg[jpeg.Length / 2], jpeg[jpeg.Length / 2 + 1]) = (0xFF, code);
		Strip(TestImages.WithMetadata(jpeg, orientation: 1), SKEncodedImageFormat.Jpeg).Should().Equal(jpeg);
	}

	private static byte[] Strip(byte[] data, SKEncodedImageFormat format) =>
		ImageMetadata.Strip(data, $"image/{format.ToString().ToLowerInvariant()}");

	private static string Text(byte[] data) => Encoding.Latin1.GetString(data);

	/// <summary>Of the big-endian block <see cref="ImageMetadata"/> writes; Skia doesn't read a PNG's.</summary>
	private static int Orientation(byte[] data)
	{
		var tag = data.AsSpan().IndexOf((byte[])[0x01, 0x12, 0, 3, 0, 0, 0, 1, 0]);
		var value = data[tag + 9];
		using var codec = SKCodec.Create(new MemoryStream(data));
		if (codec.EncodedFormat != SKEncodedImageFormat.Png)
			((int)codec.EncodedOrigin).Should().Be(value);
		return value;
	}

	private static byte[] Pixels(byte[] data)
	{
		using var bitmap = SKBitmap.Decode(data);
		return bitmap.Bytes;
	}
}
