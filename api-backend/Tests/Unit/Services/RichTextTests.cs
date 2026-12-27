using System.Text.Json;
using api_backend.Models.Pages;
using api_backend.Services.Pages;
using AwesomeAssertions;

namespace api_backend.Tests.Unit.Services;

public class RichTextTests
{
	private static RichTextNode Doc(string content) =>
		JsonSerializer.Deserialize<RichTextNode>($$"""{ "type": "doc", "content": [{{content}}] }""", JsonSerializerOptions.Web)!;

	private static string P(string content) => $$"""{ "type": "paragraph", "content": [{{content}}] }""";

	private static string Link(string href) =>
		P($$"""{ "type": "text", "text": "x", "marks": [{ "type": "link", "attrs": { "href": {{JsonSerializer.Serialize(href)}} } }] }""");

	[Fact]
	public void Normalize_KeepsEveryNodeAndMark_AndDropsDefaults()
	{
		var (value, error) = RichText.Normalize(Doc("""
			{ "type": "heading", "attrs": { "level": 2, "textAlign": "center" }, "content": [{ "type": "text", "text": "Hi" }] },
			{ "type": "paragraph", "attrs": { "textAlign": "left" }, "content": [
				{ "type": "text", "text": "Read ", "marks": [] },
				{ "type": "text", "text": "" },
				{ "type": "hardBreak" },
				{ "type": "text", "text": "this", "marks": [{ "type": "bold" }, { "type": "italic" }, { "type": "underline" },
					{ "type": "link", "attrs": { "href": "/about" } }] }] },
			{ "type": "horizontalRule" },
			{ "type": "paragraph", "content": [] }
			"""));

		error.Should().BeNull();
		JsonSerializer.Serialize(value, JsonSerializerOptions.Web).Should().Be(
			"""{"type":"doc","content":[{"type":"heading","attrs":{"level":2,"textAlign":"center"},"content":[{"type":"text","text":"Hi"}]},"""
			+ """{"type":"paragraph","content":[{"type":"text","text":"Read "},{"type":"hardBreak"},{"type":"text","text":"this","marks":"""
			+ """[{"type":"bold"},{"type":"italic"},{"type":"underline"},{"type":"link","attrs":{"href":"/about"}}]}]},"""
			+ """{"type":"horizontalRule"},{"type":"paragraph"}]}""");
	}

	[Fact]
	public void Normalize_WithoutTextOrDivider_IsNull()
	{
		RichText.Normalize(null).Should().Be(((RichTextNode?)null, (string?)null));
		RichText.Normalize(Doc("")).Value.Should().BeNull();
		RichText.Normalize(Doc(P("") + "," + P("""{ "type": "text", "text": "  " }, { "type": "hardBreak" }"""))).Value.Should().BeNull();
		RichText.Normalize(Doc("""{ "type": "horizontalRule" }""")).Value.Should().NotBeNull();
	}

	[Theory]
	[InlineData("""{ "type": "text", "text": "loose" }""")]
	[InlineData("""{ "type": "doc" }""")]
	[InlineData("""{ "type": "heading" }""")]
	[InlineData("""{ "type": "heading", "attrs": { "level": 1 } }""")]
	[InlineData("""{ "type": "heading", "attrs": { "level": 5 } }""")]
	[InlineData("""{ "type": "paragraph", "attrs": { "level": 2 } }""")]
	[InlineData("""{ "type": "paragraph", "attrs": { "textAlign": 7 } }""")]
	[InlineData("""{ "type": "paragraph", "text": "x" }""")]
	[InlineData("""{ "type": "paragraph", "content": [{ "type": "paragraph" }] }""")]
	[InlineData("""{ "type": "paragraph", "content": [{ "type": "text" }] }""")]
	[InlineData("""{ "type": "paragraph", "content": [null] }""")]
	[InlineData("""{ "type": "paragraph", "content": [{ "type": "text", "text": "x", "marks": [{ "type": "bold", "attrs": { "href": "/a" } }] }] }""")]
	[InlineData("""{ "type": "paragraph", "content": [{ "type": "text", "text": "x", "marks": [{ "type": "bold" }, { "type": "bold" }] }] }""")]
	[InlineData("""{ "type": "paragraph", "content": [{ "type": "text", "text": "x", "marks": [{ "type": "link" }] }] }""")]
	[InlineData("""{ "type": "horizontalRule", "content": [{ "type": "paragraph" }] }""")]
	[InlineData("null")]
	public void Normalize_RejectsAnythingElse(string node) => RichText.Normalize(Doc(node)).Error.Should().NotBeNull();

	/// <summary>URLs the editor's tests read too: a link only the editor accepts would block saving the page.</summary>
	public static IEnumerable<TheoryDataRow<string, bool>> SharedLinks()
	{
		var links = JsonSerializer.Deserialize<Dictionary<string, string[]>>(
			File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "richTextLinks.json")))!;
		return links.SelectMany(list => list.Value.Select(href => new TheoryDataRow<string, bool>(href, list.Key == "accepted")));
	}

	[Theory]
	[MemberData(nameof(SharedLinks))]
	[InlineData("JavaScript:alert(1)", false)]
	[InlineData(" javascript:alert(1)", false)]
	public void Links(string href, bool ok) => (RichText.Normalize(Doc(Link(href))).Error is null).Should().Be(ok);

	[Fact]
	public void Links_HaveAMaximumLength_AndTheErrorNamesTheLink()
	{
		static string OfLength(int length) => "https://example.com/".PadRight(length, 'a');
		RichText.Normalize(Doc(Link(OfLength(RichText.MaxHrefLength)))).Error.Should().BeNull();
		RichText.Normalize(Doc(Link(OfLength(RichText.MaxHrefLength + 1)))).Error.Should().Contain("https://example.com/aaa").And.Contain("…");
		RichText.Normalize(Doc(Link("https://example.com,"))).Error.Should().Contain("\"https://example.com,\"");
	}

	[Fact]
	public void Limits()
	{
		RichText.Normalize(Doc(string.Join(',', Enumerable.Repeat(P(""), RichText.MaxNodes + 1)))).Error.Should().Contain("elements");
		RichText.Normalize(Doc(P($$"""{ "type": "text", "text": "{{new string('a', RichText.MaxTextLength + 1)}}" }"""))).Error
			.Should().Contain("characters");
	}

	[Fact]
	public void FirstParagraph_SkipsHeadingsAndEmptyOnes_AsPlainText()
	{
		RichText.FirstParagraph(null).Should().Be("");
		RichText.FirstParagraph(Doc("""{ "type": "heading", "attrs": { "level": 2 }, "content": [{ "type": "text", "text": "Title" }] },"""
			+ P("") + "," + P("""
				{ "type": "text", "text": "One " }, { "type": "text", "text": "two", "marks": [{ "type": "bold" }] },
				{ "type": "hardBreak" }, { "type": "text", "text": "three" }
				"""))).Should().Be("One two three");
	}
}
