using System.Text.Json.Serialization;
using api_backend.Models.Site;

namespace api_backend.Services.Cms;

/// <summary>
/// A per-page field the instance declares (<c>cms.config.json</c> → <c>pageFields</c>): edited in the page settings,
/// stored with the page's content, read by the instance's templates/overrides as <c>page.fields.&lt;key&gt;</c>. The
/// CMS gives the values no meaning.
/// </summary>
public sealed record PageFieldDef
{
	/// <summary>camelCase identifier.</summary>
	public required string Key { get; init; }
	public required string Label { get; init; }
	public PageFieldType Type { get; init; } = PageFieldType.Text;
	/// <summary>Help text under the field (optional).</summary>
	public string? Hint { get; init; }
	/// <summary>Type <c>select</c> only: the choices; an empty value = nothing chosen (not offered with a <see cref="Default"/>).</summary>
	public List<PageFieldOption> Options { get; init; } = [];
	/// <summary>
	/// Types <c>select</c> and <c>checkbox</c>: what the instance's code takes an empty value for, shown by the editor
	/// then. Not stored, not filled in. A checkbox without one is off.
	/// </summary>
	public string? Default { get; init; }
	/// <summary>The same for posts, where it differs from <see cref="Default"/>.</summary>
	public string? PostDefault { get; init; }
	/// <summary>Title of the page settings section the field sits in, with the others of that group; none = "More settings".</summary>
	public string? Group { get; init; }
}

public sealed record PageFieldOption
{
	public required string Value { get; init; }
	public required string Label { get; init; }
}

/// <summary>Values are strings: text as is, image = a media id, checkbox = <c>"true"</c> / <c>"false"</c>, select = an option's value.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PageFieldType>))]
public enum PageFieldType
{
	[JsonStringEnumMemberName("text")] Text,
	[JsonStringEnumMemberName("image")] Image,
	[JsonStringEnumMemberName("checkbox")] Checkbox,
	[JsonStringEnumMemberName("select")] Select,
}

/// <summary>A page's field values by key; only filled ones are stored (missing = empty, the instance's default).</summary>
public static class PageFieldValues
{
	public const int MaxTextLength = ConfigLimits.MaxValueLength;

	/// <summary>
	/// Validates <paramref name="input"/> against the fields: known keys, checkbox <c>true</c>/<c>false</c>, select one of
	/// its options, image a media id (existence is not checked: a deleted image renders nothing, as in blocks), text
	/// length. Strings trimmed, empty values dropped.
	/// </summary>
	public static (Dictionary<string, string>? Values, string? Error) Normalize(List<PageFieldDef> fields,
		Dictionary<string, string>? input)
	{
		var values = new Dictionary<string, string>();
		foreach (var (key, raw) in input ?? [])
		{
			var field = fields.FirstOrDefault(f => f.Key == key);
			if (field is null)
				return (null, $"Unknown page field \"{key}\".");
			var value = raw?.Trim() ?? "";
			if (value.Length == 0)
				continue;
			var error = field.Type switch
			{
				PageFieldType.Text when value.Length > MaxTextLength =>
					$"\"{field.Label}\" exceeds {MaxTextLength} characters.",
				PageFieldType.Image when !Guid.TryParse(value, out _) => $"\"{field.Label}\" must be a media id.",
				PageFieldType.Checkbox when value is not ("true" or "false") => $"\"{field.Label}\" must be true or false.",
				PageFieldType.Select when field.Options.All(o => o.Value != value) =>
					$"\"{field.Label}\" must be one of its options.",
				_ => null,
			};
			if (error is not null)
				return (null, error);
			values[key] = field.Type == PageFieldType.Image ? Guid.Parse(value).ToString() : value;
		}
		return (values, null);
	}

	/// <summary>Stored values fitted to the fields (the config may have changed since): unknown keys and options dropped.</summary>
	public static Dictionary<string, string> Fit(List<PageFieldDef> fields, Dictionary<string, string>? stored) =>
		(stored ?? []).Where(v => !string.IsNullOrEmpty(v.Value) && fields.FirstOrDefault(f => f.Key == v.Key) is { } field
				&& (field.Type != PageFieldType.Select || field.Options.Any(o => o.Value == v.Value)))
			.ToDictionary();

	/// <summary>The media ids among image values.</summary>
	public static IEnumerable<Guid> MediaIds(List<PageFieldDef> fields, Dictionary<string, string>? values) =>
		(values ?? []).Where(v => fields.FirstOrDefault(f => f.Key == v.Key)?.Type == PageFieldType.Image)
			.Select(v => Guid.TryParse(v.Value, out var id) ? id : Guid.Empty)
			.Where(id => id != Guid.Empty);

	/// <summary>A page's media outside its blocks: the hero and the image values.</summary>
	public static IEnumerable<Guid> MediaIds(List<PageFieldDef> fields, Guid? hero, Dictionary<string, string>? values) =>
		hero is { } id ? MediaIds(fields, values).Append(id) : MediaIds(fields, values);

	/// <summary>Order-independent equality (snapshot compare).</summary>
	public static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) =>
		a.Count == b.Count && a.All(v => b.GetValueOrDefault(v.Key) == v.Value);
}
