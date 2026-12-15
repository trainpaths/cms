using api_backend.Services.Cms;
using AwesomeAssertions;

namespace api_backend.Tests.Unit.Services;

public class PageFieldValuesTests
{
	private static readonly List<PageFieldDef> Fields =
	[
		new() { Key = "text", Label = "Text" },
		new() { Key = "image", Label = "Image", Type = PageFieldType.Image },
		new() { Key = "flag", Label = "Flag", Type = PageFieldType.Checkbox },
		new()
		{
			Key = "footer",
			Label = "Footer",
			Type = PageFieldType.Select,
			Options = [new() { Value = "rich", Label = "Rich" }, new() { Value = "slim", Label = "Slim" }],
		},
	];

	[Fact]
	public void Normalize_TrimsDropsEmptyAndFormatsMediaIds()
	{
		var id = Guid.NewGuid();
		var (values, error) = PageFieldValues.Normalize(Fields, new()
		{
			["text"] = "  Hello ", ["image"] = id.ToString("N").ToUpperInvariant(), ["flag"] = "", ["footer"] = "slim",
		});
		error.Should().BeNull();
		values.Should().BeEquivalentTo(new Dictionary<string, string>
		{
			["text"] = "Hello", ["image"] = id.ToString(), ["footer"] = "slim",
		});
	}

	[Theory]
	[InlineData("other", "x", "*Unknown page field*")]
	[InlineData("image", "logo.png", "*media id*")]
	[InlineData("flag", "yes", "*true or false*")]
	[InlineData("footer", "fancy", "*one of its options*")]
	public void Normalize_RejectsUnknownKeysAndBadValues(string key, string value, string message)
	{
		var (values, error) = PageFieldValues.Normalize(Fields, new() { [key] = value });
		values.Should().BeNull();
		error.Should().Match(message);
	}

	[Fact]
	public void Normalize_RejectsTooLongText() =>
		PageFieldValues.Normalize(Fields, new() { ["text"] = new string('x', PageFieldValues.MaxTextLength + 1) })
			.Error.Should().Match("*exceeds*");

	[Fact]
	public void Fit_DropsWhatTheConfigNoLongerHas() =>
		PageFieldValues.Fit(Fields, new() { ["text"] = "Hi", ["gone"] = "x", ["footer"] = "removed" })
			.Should().BeEquivalentTo(new Dictionary<string, string> { ["text"] = "Hi" });

	[Fact]
	public void MediaIds_OnlyImageFields()
	{
		var id = Guid.NewGuid();
		PageFieldValues.MediaIds(Fields, new() { ["image"] = id.ToString(), ["text"] = Guid.NewGuid().ToString() })
			.Should().Equal(id);
	}

	[Fact]
	public void Same_IgnoresOrder() =>
		PageFieldValues.Same(new() { ["a"] = "1", ["b"] = "2" }, new() { ["b"] = "2", ["a"] = "1" }).Should().BeTrue();
}
