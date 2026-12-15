using api_backend.Models.Site;

namespace api_backend.Models.Dto;

/// <summary>
/// Site config as served to the admin form and the public site, shaped by the instance config's schema: every field
/// (empty when not filled) and every group (its entries in the owner's order, labels resolved). Logo/icon/share image
/// are resolved media. Not owner-edited: <see cref="FooterLinks"/> (published pages marked <c>footer</c> in the instance
/// config).
/// </summary>
public record SiteConfigResponse(
	Dictionary<string, string> Fields,
	Dictionary<string, List<ConfigEntry>> Groups,
	MediaRef? Logo,
	MediaRef? Icon,
	MediaRef? ShareImage,
	DateTimeOffset? UpdatedAt,
	List<FooterLink> FooterLinks,
	SiteFooterConfig Footer);

/// <summary>
/// Footer defaults: <see cref="Pages"/> / <see cref="Posts"/> = the variant key for each page kind (always a configured
/// one), <see cref="Values"/> = the site-wide field values (variant → field → value, filled ones only),
/// <see cref="Media"/> = the media of its image values.
/// </summary>
public record SiteFooterConfig(
	string Pages,
	string Posts,
	Dictionary<string, Dictionary<string, string>> Values,
	List<MediaRef> Media);

/// <summary>Footer defaults to save; <c>""</c> variant = the instance config's default. Values replace all stored ones.</summary>
public record SiteFooterInput(
	string? Pages,
	string? Posts,
	Dictionary<string, Dictionary<string, string>>? Values);

/// <summary>A group entry; <see cref="Label"/> = the preset's label, or the key for a custom entry.</summary>
public record ConfigEntry(string Id, string Key, string Label, ConfigFieldType Type, string Value, ConfigAddress? Address);

public record FooterLink(string Title, string Slug);

/// <summary>
/// Full replace: fields by key, each group's entries in order (entries without an id get one); null media ids clear.
/// Validated against the instance config's schema. <see cref="Footer"/> null keeps the stored footer defaults.
/// </summary>
public record UpdateSiteConfigRequest(
	Dictionary<string, string>? Fields,
	Dictionary<string, List<ConfigEntryValue>>? Groups,
	Guid? LogoMediaId,
	Guid? IconMediaId,
	Guid? ShareImageMediaId = null,
	SiteFooterInput? Footer = null);
