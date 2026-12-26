using api_backend.Services.Media;
using AwesomeAssertions;
using SkiaSharp;

namespace api_backend.Tests.Unit.Services;

public class ImageVariantsTests
{
	[Theory]
	// never upscaled: the first step that holds the whole image has the original's size
	[InlineData(200, 100, "320:200x100")]
	[InlineData(320, 100, "320:320x100")]
	[InlineData(1000, 500, "320:320x160 640:640x320 960:960x480 1280:1000x500")]
	[InlineData(2400, 600, "320:320x80 640:640x160 960:960x240 1280:1280x320 1920:1920x480")]
	public void Create_WebpAtTheFixedWidths_NeverUpscaled(int width, int height, string expected)
	{
		var variants = ImageVariants.Create(TestImages.Photo(width, height));

		string.Join(' ', variants.Select(v =>
		{
			var (w, h, format) = TestImages.Describe(v.Data);
			format.Should().Be(SKEncodedImageFormat.Webp);
			return $"{v.Step}:{w}x{h}";
		})).Should().Be(expected);
	}

	[Fact]
	public void Create_LargeJpeg_IsDecodedSmallerButKeepsTheWidths()
	{
		var variants = ImageVariants.Create(TestImages.Photo(8000, 800, SKEncodedImageFormat.Jpeg));
		variants.Select(v => TestImages.Describe(v.Data)).Select(d => (d.Width, d.Height)).Should()
			.Equal((320, 32), (640, 64), (960, 96), (1280, 128), (1920, 192));
	}

	[Fact]
	public void Create_NothingSmallerThanTheOriginal_IsLeftOut()
	{
		// one flat colour: a few hundred bytes as PNG
		using var bitmap = new SKBitmap(500, 500);
		bitmap.Erase(SKColors.Teal);
		using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
		var original = png.ToArray();
		ImageVariants.Create(original).Should().OnlyContain(v => v.Data.Length < original.Length);
	}

	// where the stored top left (red) and top right (green) quadrants belong
	[Theory]
	[InlineData(1, "TL", "TR")]
	[InlineData(2, "TR", "TL")]
	[InlineData(3, "BR", "BL")]
	[InlineData(4, "BL", "BR")]
	[InlineData(5, "TL", "BL")]
	[InlineData(6, "TR", "BR")]
	[InlineData(7, "BR", "TR")]
	[InlineData(8, "BL", "TL")]
	public void ExifOrientation_IsApplied(byte orientation, string red, string green)
	{
		var jpeg = TestImages.WithOrientation(TestImages.Quadrants(800, 400, SKEncodedImageFormat.Jpeg), orientation);
		var expected = orientation >= 5 ? new ImageSize(400, 800) : new ImageSize(800, 400);

		ImageVariants.ReadSize(jpeg).Should().Be(expected);
		var variant = ImageVariants.Create(jpeg).First();
		using var bitmap = SKBitmap.Decode(variant.Data);
		(bitmap.Width, bitmap.Height).Should().Be((320, 320 * expected.Height / expected.Width));
		IsNear(At(bitmap, red), SKColors.Red).Should().BeTrue($"red is {At(bitmap, red)}");
		IsNear(At(bitmap, green), SKColors.Lime).Should().BeTrue($"green is {At(bitmap, green)}");

		static SKColor At(SKBitmap b, string corner) => b.GetPixel(
			corner[1] == 'L' ? b.Width / 4 : b.Width * 3 / 4, corner[0] == 'T' ? b.Height / 4 : b.Height * 3 / 4);
		static bool IsNear(SKColor a, SKColor b) =>
			Math.Abs(a.Red - b.Red) < 30 && Math.Abs(a.Green - b.Green) < 30 && Math.Abs(a.Blue - b.Blue) < 30;
	}

	[Fact]
	public void TransparentPng_StaysTransparent()
	{
		var variant = ImageVariants.Create(TestImages.TransparentPng(800)).First();
		using var bitmap = SKBitmap.Decode(variant.Data);
		bitmap.GetPixel(5, 5).Alpha.Should().Be(0);
		((int)bitmap.GetPixel(160, 160).Alpha).Should().BeInRange(120, 136);
		((int)bitmap.GetPixel(160, 160).Red).Should().BeGreaterThan(180, "not darkened by the transparency");
	}

	[Fact]
	public void Animations_AreLeftAlone()
	{
		ImageVariants.Create(TestImages.AnimatedWebp).Should().BeEmpty();
		ImageVariants.ReadSize(TestImages.AnimatedWebp).Should().Be(new ImageSize(400, 40));

		var png = TestImages.Photo(400, 100);
		ImageVariants.Create(png).Should().NotBeEmpty();
		ImageVariants.Create(TestImages.AsAnimatedPng(png)).Should().BeEmpty();
	}

	[Fact]
	public void TooManyPixels_IsNotDecoded()
	{
		var bomb = TestImages.PngBomb(30_000, 30_000);
		ImageVariants.ReadSize(bomb)!.Value.Pixels.Should().BeGreaterThan(ImageVariants.MaxPixels);
		ImageVariants.Create(bomb).Should().BeEmpty();
	}

	[Fact]
	public void Damaged_HasNoVariants()
	{
		ImageVariants.ReadSize([1, 2, 3]).Should().BeNull();
		ImageVariants.Create([1, 2, 3]).Should().BeEmpty();
		ImageVariants.Create(TestImages.Photo(700, 700)[..5000]).Should().BeEmpty();
	}
}
