using System.Text.Json.Serialization;
using api_backend.Models.Site;

namespace api_backend.Services.Cms;

/// <summary>
/// A footer the instance offers (<c>cms.config.json</c> → <c>footers</c>): the instance's <c>SiteFooter</c> override
/// renders it by <see cref="Key"/>. <see cref="Fields"/>: its content, set site-wide in Configuration and overridable
/// per page.
/// </summary>
public sealed record FooterVariantDef
{
	/// <summary>camelCase identifier: what <c>SiteFooter</c> receives as <c>footer.variant</c>.</summary>
	public required string Key { get; init; }
	public required string Label { get; init; }
	public List<FooterFieldDef> Fields { get; init; } = [];

	public FooterFieldDef? Field(string key) => Fields.FirstOrDefault(f => f.Key == key);
}

public sealed record FooterFieldDef
{
	/// <summary>camelCase identifier: <c>footer.values.&lt;key&gt;</c>.</summary>
	public required string Key { get; init; }
	public required string Label { get; init; }
	public FooterFieldType Type { get; init; } = FooterFieldType.Text;
}

/// <summary>Values are strings: text as is, image = a media id, checkbox = <c>"true"</c> / <c>"false"</c>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FooterFieldType>))]
public enum FooterFieldType
{
	[JsonStringEnumMemberName("text")] Text,
	[JsonStringEnumMemberName("image")] Image,
	[JsonStringEnumMemberName("checkbox")] Checkbox,
}

/// <summary>
/// Footer values by variant key, then field key. The site config holds the site-wide ones, a page its overrides
/// (only non-empty: a missing field = the site-wide value).
/// </summary>
public static class FooterValues
{
	public const string DefaultKey = "default";
	public const int MaxTextLength = ConfigLimits.MaxValueLength;

	/// <summary>No <c>footers</c> in the instance config: the core footer, nothing to fill in.</summary>
	public static List<FooterVariantDef> CoreVariants() => [new() { Key = DefaultKey, Label = "Default" }];

	public static Dictionary<string, Dictionary<string, string>> Empty() => [];

	/// <summary>
	/// Validates <paramref name="input"/> against the variants: known variant and field keys, checkbox
	/// <c>true</c>/<c>false</c>, image a media id (existence is the caller's check), text length. Strings trimmed, empty
	/// values and variants dropped.
	/// </summary>
	public static (Dictionary<string, Dictionary<string, string>>? Values, string? Error) Normalize(
		List<FooterVariantDef> variants, Dictionary<string, Dictionary<string, string>>? input)
	{
		var values = Empty();
		foreach (var (variantKey, fields) in input ?? [])
		{
			var variant = variants.FirstOrDefault(v => v.Key == variantKey);
			if (variant is null)
				return (null, $"Unknown footer \"{variantKey}\".");
			var normalized = new Dictionary<string, string>();
			foreach (var (fieldKey, raw) in fields ?? [])
			{
				var field = variant.Field(fieldKey);
				if (field is null)
					return (null, $"Footer \"{variant.Label}\" has no field \"{fieldKey}\".");
				var value = raw?.Trim() ?? "";
				if (value.Length == 0)
					continue;
				var name = $"Footer \"{variant.Label}\": \"{field.Label}\"";
				var error = field.Type switch
				{
					FooterFieldType.Text when value.Length > MaxTextLength =>
						$"{name} exceeds {MaxTextLength} characters.",
					FooterFieldType.Image when !Guid.TryParse(value, out _) => $"{name} must be a media id.",
					FooterFieldType.Checkbox when value is not ("true" or "false") => $"{name} must be true or false.",
					_ => null,
				};
				if (error is not null)
					return (null, error);
				normalized[fieldKey] = field.Type == FooterFieldType.Image ? Guid.Parse(value).ToString() : value;
			}
			if (normalized.Count > 0)
				values[variantKey] = normalized;
		}
		return (values, null);
	}

	/// <summary>Stored values fitted to the variants (the config may have changed since): unknown keys dropped.</summary>
	public static Dictionary<string, Dictionary<string, string>> Fit(List<FooterVariantDef> variants,
		Dictionary<string, Dictionary<string, string>>? stored) =>
		(stored ?? []).Where(v => variants.Any(d => d.Key == v.Key))
			.Select(v => (v.Key, Fields: (v.Value ?? [])
				.Where(f => variants.First(d => d.Key == v.Key).Field(f.Key) is not null && !string.IsNullOrEmpty(f.Value))
				.ToDictionary()))
			.Where(v => v.Fields.Count > 0)
			.ToDictionary(v => v.Key, v => v.Fields);

	/// <summary>The media ids among image values.</summary>
	public static IEnumerable<Guid> MediaIds(List<FooterVariantDef> variants,
		Dictionary<string, Dictionary<string, string>> values) =>
		values.SelectMany(v => v.Value.Select(f => (Variant: v.Key, Field: f.Key, f.Value)))
			.Where(f => variants.FirstOrDefault(d => d.Key == f.Variant)?.Field(f.Field)?.Type == FooterFieldType.Image)
			.Select(f => Guid.TryParse(f.Value, out var id) ? id : Guid.Empty)
			.Where(id => id != Guid.Empty);

	/// <summary>A configured variant key, else <c>""</c> (= the default for the page's kind).</summary>
	public static string FitVariant(List<FooterVariantDef> variants, string? key) =>
		key is not null && variants.Any(v => v.Key == key) ? key : "";
}
