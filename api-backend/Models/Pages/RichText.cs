using System.Text.Json;
using System.Text.Json.Serialization;

namespace api_backend.Models.Pages;

[JsonConverter(typeof(JsonStringEnumConverter<RichTextNodeType>))]
public enum RichTextNodeType
{
	[JsonStringEnumMemberName("doc")] Doc,
	[JsonStringEnumMemberName("paragraph")] Paragraph,
	[JsonStringEnumMemberName("heading")] Heading,
	[JsonStringEnumMemberName("horizontalRule")] HorizontalRule,
	[JsonStringEnumMemberName("text")] Text,
	[JsonStringEnumMemberName("hardBreak")] HardBreak,
}

[JsonConverter(typeof(JsonStringEnumConverter<RichTextMarkType>))]
public enum RichTextMarkType
{
	[JsonStringEnumMemberName("bold")] Bold,
	[JsonStringEnumMemberName("italic")] Italic,
	[JsonStringEnumMemberName("underline")] Underline,
	[JsonStringEnumMemberName("link")] Link,
}

[JsonConverter(typeof(JsonStringEnumConverter<RichTextAlign>))]
public enum RichTextAlign
{
	[JsonStringEnumMemberName("left")] Left,
	[JsonStringEnumMemberName("center")] Center,
	[JsonStringEnumMemberName("right")] Right,
}

/// <summary>
/// One node of a rich text (Text blocks, posts, newsletter emails); the stored value is the <c>doc</c> node. The JSON is the editor's (Tiptap) document,
/// limited to these nodes, marks and attributes: anything else fails to deserialize (400). What belongs where is
/// checked by <see cref="Services.Pages.RichText"/>. Compare documents as JSON
/// (<see cref="Services.Pages.RichText.Same"/>): <c>==</c> compares the lists by reference.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RichTextNode(
	RichTextNodeType Type,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RichTextAttrs? Attrs = null,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<RichTextNode>? Content = null,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text = null,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<RichTextMark>? Marks = null);

/// <summary><see cref="Level"/>: headings, 2-4 (the post title is the page's only h1). <see cref="TextAlign"/>: null = left.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RichTextAttrs(
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Level = null,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RichTextAlign? TextAlign = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RichTextMark(
	RichTextMarkType Type,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RichTextMarkAttrs? Attrs = null);

/// <summary>Links only: http(s), mailto, tel, a site path or an anchor.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RichTextMarkAttrs(string Href);
