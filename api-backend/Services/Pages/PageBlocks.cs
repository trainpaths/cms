using System.Text.Json;
using System.Text.RegularExpressions;
using api_backend.Models.Pages;

namespace api_backend.Services.Pages;

/// <summary>
/// Block trees as data: structure and limits, no knowledge of block types (those are the frontend's).
/// </summary>
public static partial class PageBlocks
{
	public const int MaxDepth = 10;
	public const int MaxBlocks = 2000;

	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

	[GeneratedRegex("^[a-z0-9-]+$")]
	private static partial Regex NamePattern();

	/// <summary>Blocks at all depths (<see cref="Page.BlockCount"/>).</summary>
	public static int Count(List<Block> blocks) =>
		blocks.Sum(b => 1 + Count(b.InnerBlocks ?? []));

	public static List<Block> Clone(List<Block> blocks) =>
		JsonSerializer.Deserialize<List<Block>>(JsonSerializer.Serialize(blocks, Json), Json)!;

	/// <summary>
	/// The same content. Key order doesn't count: jsonb reorders the keys of attributes and rich text, a tree just sent
	/// still has the editor's order.
	/// </summary>
	public static bool Same(List<Block> a, List<Block> b) =>
		JsonElement.DeepEquals(JsonSerializer.SerializeToElement(a, Json), JsonSerializer.SerializeToElement(b, Json));

	/// <summary>
	/// Returns an error message for the first invalid block, or null when the tree is valid.
	/// Also normalizes explicit JSON nulls for <c>attributes</c>/<c>innerBlocks</c> to empty collections, and rich text
	/// documents (<see cref="RichText.Normalize(JsonElement, RichText.Usage)"/>). Their limits count for the whole page, per language.
	/// </summary>
	public static string? Validate(List<Block> blocks)
	{
		var count = 0;
		// by language code, "" = the attributes themselves
		var richText = new Dictionary<string, RichText.Usage>();
		return Walk(blocks, 1);

		string? CheckValues(Dictionary<string, JsonElement> values, string code, string label)
		{
			foreach (var (key, value) in values.Where(v => !IsPrimitive(v.Value)).ToList())
			{
				if (value.ValueKind != JsonValueKind.Object)
					return $"{label}{key}' must be a string, number, boolean or rich text document.";
				if (!richText.TryGetValue(code, out var usage))
					richText[code] = usage = new RichText.Usage();
				var (document, error) = RichText.Normalize(value, usage);
				if (error is not null)
					return $"{label}{key}' must be a string, number, boolean or rich text document: {error}";
				values[key] = document;
			}
			return null;
		}

		string? Walk(List<Block> level, int depth)
		{
			if (depth > MaxDepth)
				return $"Blocks may be nested at most {MaxDepth} levels deep.";
			foreach (var block in level)
			{
				if (++count > MaxBlocks)
					return $"A page may contain at most {MaxBlocks} blocks.";
				if (string.IsNullOrWhiteSpace(block.Id) || block.Id.Length > 64)
					return "Every block needs an id of at most 64 characters.";
				if (string.IsNullOrEmpty(block.Name) || block.Name.Length > 64 || !NamePattern().IsMatch(block.Name))
					return $"Invalid block name '{block.Name}'.";
				block.Attributes ??= new();
				block.InnerBlocks ??= [];
				if (CheckValues(block.Attributes, "", $"Block '{block.Id}': attribute '") is { } attributeError)
					return attributeError;
				if (block.Translations is not null)
				{
					foreach (var (code, values) in block.Translations)
					{
						if (!PageTexts.IsLanguageCode(code))
							return $"Block '{block.Id}': '{code}' is not a language code.";
						if (values is null)
							return $"Block '{block.Id}': translations of '{code}' must be an object.";
						if (CheckValues(values, code, $"Block '{block.Id}': translation '{code}.") is { } translationError)
							return translationError;
					}
					// stored without empty languages; none left = no translations key
					foreach (var code in block.Translations.Where(t => t.Value.Count == 0).Select(t => t.Key).ToList())
						block.Translations.Remove(code);
					if (block.Translations.Count == 0)
						block.Translations = null;
				}
				if (block.TranslationSources is not null)
				{
					foreach (var (code, hashes) in block.TranslationSources)
					{
						if (!PageTexts.IsLanguageCode(code))
							return $"Block '{block.Id}': '{code}' is not a language code.";
						if (hashes is null || hashes.Values.Any(h => h is null || h.Length > PageTexts.MaxSourceHashLength))
							return $"Block '{block.Id}': translation sources of '{code}' must be strings of at most {PageTexts.MaxSourceHashLength} characters.";
					}
					foreach (var code in block.TranslationSources.Where(t => t.Value.Count == 0).Select(t => t.Key).ToList())
						block.TranslationSources.Remove(code);
					if (block.TranslationSources.Count == 0)
						block.TranslationSources = null;
				}
				if (Walk(block.InnerBlocks, depth + 1) is { } error)
					return error;
			}
			return null;
		}
	}

	private static bool IsPrimitive(JsonElement value) =>
		value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False;
}
