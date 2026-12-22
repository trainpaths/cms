using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace api_backend.Models.Dto;

/// <summary><c>html</c>: tags (bold, links) stay on the words they mark and text is entity-encoded, both ways.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TranslateFormat>))]
public enum TranslateFormat
{
	[JsonStringEnumMemberName("text")] Text,
	[JsonStringEnumMemberName("html")] Html,
}

/// <summary>
/// <see cref="Target"/>: a configured non-default language code; the source is the default language.
/// <see cref="Format"/> of all texts, plain text when omitted.
/// </summary>
public record TranslateRequest([Required, MaxLength(3)] string Target, [Required] List<string> Texts,
	TranslateFormat? Format = null);

/// <summary>Same order and count as the request's texts.</summary>
public record TranslateResponse(List<string> Texts);
