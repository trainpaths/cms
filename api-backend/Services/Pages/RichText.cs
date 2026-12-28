using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using api_backend.Models.Pages;
using api_backend.Services.Menus;

namespace api_backend.Services.Pages;

/// <summary>Validation and plain text of rich text documents (<see cref="RichTextNode"/>).</summary>
public static partial class RichText
{
	/// <summary>All nodes of a document: paragraphs, headings, dividers, text runs, line breaks.</summary>
	public const int MaxNodes = 10_000;
	/// <summary>Characters of all text runs together.</summary>
	public const int MaxTextLength = 200_000;
	public const int MaxHrefLength = 2000;

	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
	private static readonly JsonElement Empty = JsonSerializer.SerializeToElement("");

	/// <summary>What was counted towards the limits so far: pass the same one for documents that share them.</summary>
	public sealed class Usage
	{
		internal int Nodes;
		internal int Length;
	}

	/// <summary>
	/// A document inside raw JSON (block attributes and their translations), normalized like <see cref="Normalize(RichTextNode?, Usage?)"/>;
	/// without text or dividers = "", which counts as no text everywhere (empty attribute, missing translation).
	/// </summary>
	public static (JsonElement Value, string? Error) Normalize(JsonElement value, Usage usage)
	{
		// {} would deserialize to an empty document
		if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("type", out _))
			return (default, "Not a rich text document.");
		try
		{
			var (doc, error) = Normalize(value.Deserialize<RichTextNode>(Json), usage);
			return error is not null ? (default, error) : (doc is null ? Empty : JsonSerializer.SerializeToElement(doc, Json), null);
		}
		catch (JsonException)
		{
			return (default, "Not a rich text document.");
		}
	}

	/// <summary>
	/// The document as it is stored, or the first error. Left alignment, empty text runs and empty lists are left
	/// out, so equal documents have equal JSON. A document without text or dividers = null.
	/// </summary>
	public static (RichTextNode? Value, string? Error) Normalize(RichTextNode? doc, Usage? usage = null)
	{
		if (doc is null)
			return (null, null);
		if (doc.Type != RichTextNodeType.Doc || doc.Attrs is not null || doc.Text is not null || doc.Marks is not null)
			return (null, "Rich text must be a document.");

		usage ??= new Usage();
		var content = new List<RichTextNode>();
		foreach (var node in doc.Content ?? [])
		{
			var (block, error) = Block(node);
			if (error is not null)
				return (null, error);
			content.Add(block!);
		}
		return (content.Any(HasContent) ? new RichTextNode(RichTextNodeType.Doc, Content: content) : null, null);

		(RichTextNode? Value, string? Error) Block(RichTextNode? node)
		{
			if (++usage.Nodes > MaxNodes)
				return (null, $"Rich text may contain at most {MaxNodes} elements.");
			if (node is null || node.Text is not null || node.Marks is not null)
				return (null, "Rich text may only contain paragraphs, headings and dividers.");
			if (node.Type == RichTextNodeType.HorizontalRule)
				return node.Attrs is null && node.Content is null or { Count: 0 }
					? (new RichTextNode(node.Type), null)
					: (null, "A rich text divider has no content.");
			if (node.Type is not (RichTextNodeType.Paragraph or RichTextNodeType.Heading))
				return (null, "Rich text may only contain paragraphs, headings and dividers.");
			var level = node.Attrs?.Level;
			if (node.Type == RichTextNodeType.Heading ? level is not (>= 2 and <= 4) : level is not null)
				return (null, "Rich text headings need a level from 2 to 4.");
			if (node.Attrs?.TextAlign is { } align && !Enum.IsDefined(align))
				return (null, "Rich text can be aligned left, center or right.");

			var inline = new List<RichTextNode>();
			foreach (var child in node.Content ?? [])
			{
				var (value, error) = Inline(child);
				if (error is not null)
					return (null, error);
				if (value is not null)
					inline.Add(value);
			}
			var textAlign = node.Attrs?.TextAlign is RichTextAlign.Left ? null : node.Attrs?.TextAlign;
			return (new RichTextNode(node.Type, level is null && textAlign is null ? null : new RichTextAttrs(level, textAlign),
				inline.Count == 0 ? null : inline), null);
		}

		// null value = an empty run, left out
		(RichTextNode? Value, string? Error) Inline(RichTextNode? node)
		{
			if (++usage.Nodes > MaxNodes)
				return (null, $"Rich text may contain at most {MaxNodes} elements.");
			if (node is null || node.Attrs is not null || node.Content is not null
				|| node.Type is not (RichTextNodeType.Text or RichTextNodeType.HardBreak)
				|| node.Type == RichTextNodeType.HardBreak != node.Text is null)
				return (null, "Rich text paragraphs and headings may only contain text and line breaks.");
			usage.Length += node.Text?.Length ?? 0;
			if (usage.Length > MaxTextLength)
				return (null, $"Rich text must be at most {MaxTextLength} characters.");
			foreach (var mark in node.Marks ?? [])
				if (MarkError(mark) is { } error)
					return (null, error);
			if (node.Marks is { } marks && marks.Select(m => m.Type).Distinct().Count() != marks.Count)
				return (null, "Rich text has the same formatting twice on one text.");
			return node.Text is { Length: 0 }
				? (null, null)
				: (node with { Marks = node.Marks is { Count: 0 } ? null : node.Marks }, null);
		}
	}

	private static string? MarkError(RichTextMark? mark)
	{
		if (mark is null || !Enum.IsDefined(mark.Type))
			return "Rich text may only be bold, italic, underlined or a link.";
		if (mark.Type != RichTextMarkType.Link)
			return mark.Attrs is null ? null : "Only rich text links have attributes.";
		return mark.Attrs?.Href is { Length: <= MaxHrefLength } href && IsLink(href)
			? null
			: $"The link \"{Shorten(mark.Attrs?.Href ?? "")}\" needs to be an http(s) URL, a path like /about, an #anchor, or a mailto: or tel: address of at most {MaxHrefLength} characters.";
	}

	private static string Shorten(string href) => href.Length > 100 ? href[..100] + "…" : href;

	/// <summary>Never <c>javascript:</c> or <c>//host</c>; mirrored by the editor (<c>core/richText.ts</c>), tested with the same URLs.</summary>
	public static bool IsLink(string href) =>
		MenuService.IsMenuUrl(href)
		|| (LinkPrefixes.Any(p => href.Length > p.Length && href.StartsWith(p, StringComparison.OrdinalIgnoreCase))
			&& !href.Any(char.IsWhiteSpace));

	private static readonly string[] LinkPrefixes = ["#", "mailto:", "tel:"];

	private static bool HasContent(RichTextNode node) =>
		node.Type == RichTextNodeType.HorizontalRule || PlainText(node).Length > 0;

	/// <summary>Text of the first non-empty paragraph (no headings); "" when there is none.</summary>
	public static string FirstParagraph(RichTextNode? doc) =>
		(doc?.Content ?? []).Where(n => n.Type == RichTextNodeType.Paragraph).Select(PlainText)
			.FirstOrDefault(t => t.Length > 0) ?? "";

	/// <summary>
	/// The same for a block's text attribute: a document, or a plain string (text from before the documents, seeds), whose
	/// paragraphs are separated by blank lines. Mirrored by the frontend (<c>toRichText</c> in <c>core/richText.ts</c>).
	/// </summary>
	public static string FirstParagraph(JsonElement text) => text.ValueKind switch
	{
		JsonValueKind.String => LineBreak().Replace(BlankLine().Split(text.GetString()!.Trim())[0].Trim(), " "),
		JsonValueKind.Object => FirstParagraph(text.Deserialize<RichTextNode>(Json)),
		_ => "",
	};

	[GeneratedRegex(@"\n\s*\n")]
	private static partial Regex BlankLine();

	[GeneratedRegex(@"\s*\n\s*")]
	private static partial Regex LineBreak();

	// line breaks as spaces
	private static string PlainText(RichTextNode block)
	{
		var sb = new StringBuilder();
		foreach (var node in block.Content ?? [])
			sb.Append(node.Text ?? " ");
		return sb.ToString().Trim();
	}
}
