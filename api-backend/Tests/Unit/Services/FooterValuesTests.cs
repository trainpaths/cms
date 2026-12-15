using api_backend.Services.Cms;
using AwesomeAssertions;

namespace api_backend.Tests.Unit.Services;

public class FooterValuesTests
{
	private static readonly List<FooterVariantDef> Variants =
	[
		new()
		{
			Key = "rich",
			Label = "Rich",
			Fields =
			[
				new() { Key = "text", Label = "Text" },
				new() { Key = "image", Label = "Image", Type = FooterFieldType.Image },
				new() { Key = "imageLeft", Label = "Image left", Type = FooterFieldType.Checkbox },
			],
		},
		new() { Key = "slim", Label = "Slim" },
	];

	[Fact]
	public void Normalize_TrimsDropsEmptyAndFormatsMediaIds()
	{
		var id = Guid.NewGuid();
		var (values, error) = FooterValues.Normalize(Variants, new()
		{
			["rich"] = new() { ["text"] = "  Hello ", ["image"] = id.ToString("N").ToUpperInvariant(), ["imageLeft"] = "" },
			["slim"] = new(),
		});
		error.Should().BeNull();
		values!.Keys.Should().Equal("rich");
		values["rich"].Should().BeEquivalentTo(new Dictionary<string, string> { ["text"] = "Hello", ["image"] = id.ToString() });
	}

	[Theory]
	[InlineData("other", "text", "x", "*Unknown footer*")]
	[InlineData("slim", "text", "x", "*has no field*")]
	[InlineData("rich", "image", "logo.png", "*media id*")]
	[InlineData("rich", "imageLeft", "yes", "*true or false*")]
	public void Normalize_RejectsUnknownKeysAndBadValues(string variant, string field, string value, string message)
	{
		var (values, error) = FooterValues.Normalize(Variants, new() { [variant] = new() { [field] = value } });
		values.Should().BeNull();
		error.Should().Match(message);
	}

	[Fact]
	public void Normalize_RejectsTooLongText() =>
		FooterValues.Normalize(Variants, new() { ["rich"] = new() { ["text"] = new string('x', FooterValues.MaxTextLength + 1) } })
			.Error.Should().Match("*exceeds*");

	[Fact]
	public void Fit_DropsWhatTheConfigNoLongerHas()
	{
		var fitted = FooterValues.Fit(Variants, new()
		{
			["rich"] = new() { ["text"] = "Hi", ["gone"] = "x" },
			["removed"] = new() { ["text"] = "x" },
			["slim"] = new() { ["text"] = "x" },
		});
		fitted.Should().BeEquivalentTo(new Dictionary<string, Dictionary<string, string>> { ["rich"] = new() { ["text"] = "Hi" } });
		FooterValues.FitVariant(Variants, "slim").Should().Be("slim");
		FooterValues.FitVariant(Variants, "removed").Should().Be("");
	}

	[Fact]
	public void MediaIds_OnlyImageFields()
	{
		var id = Guid.NewGuid();
		FooterValues.MediaIds(Variants, new() { ["rich"] = new() { ["image"] = id.ToString(), ["text"] = Guid.NewGuid().ToString() } })
			.Should().Equal(id);
	}
}
