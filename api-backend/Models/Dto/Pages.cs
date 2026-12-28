using System.ComponentModel.DataAnnotations;
using api_backend.Models.Pages;
using api_backend.Services.Pages;

// Media: the assets referenced by `mediaId` block attributes, so the page renders without extra requests.

namespace api_backend.Models.Dto;

/// <summary>
/// <see cref="HasUnpublishedChanges"/>: published, and the saved copy differs from the live one.
/// <see cref="Editable"/> false: the instance's template renders everything, the admin doesn't list the page.
/// <see cref="ExternalUrl"/>: an external post (a card leading there, no page, no blocks).
/// </summary>
public record PageSummary(
	Guid Id,
	string Title,
	string Slug,
	PageStatus Status,
	List<string> Tags,
	int BlockCount,
	DateTimeOffset CreatedAt,
	DateTimeOffset UpdatedAt,
	DateTimeOffset? PublishedAt,
	bool HasUnpublishedChanges,
	bool Locked,
	bool Editable,
	PageKind Kind,
	string? ExternalUrl);

/// <summary>
/// The working copy (what the editor saves; the public site shows the published snapshot).
/// <see cref="Template"/>, <see cref="Locked"/> (slug fixed, undeletable) and <see cref="Editable"/> (blocks writable) come
/// from the instance config's entry for the slug. <see cref="Translations"/>: title/meta per language code (block
/// text translations ride inside <see cref="Blocks"/>).
/// </summary>
public record PageDetail(
	Guid Id,
	string Title,
	string Slug,
	PageStatus Status,
	List<string> Tags,
	List<Block> Blocks,
	List<MediaRef> Media,
	DateTimeOffset CreatedAt,
	DateTimeOffset UpdatedAt,
	DateTimeOffset? PublishedAt,
	bool HasUnpublishedChanges,
	string? Template,
	bool Locked,
	bool Editable,
	string MetaTitle,
	string MetaDescription,
	Dictionary<string, PageTextTranslation> Translations,
	PageKind Kind,
	Guid? HeroMediaId,
	Dictionary<string, string> Fields,
	string? ExternalUrl);

/// <summary>
/// Slug is generated from the title when omitted. <see cref="Kind"/>: page (default) or post, fixed afterwards.
/// <see cref="ExternalUrl"/> (posts only) makes it an external post, for good (generated slug: <c>external-…</c>).
/// </summary>
public record CreatePageRequest(
	[Required, MaxLength(PageTexts.MaxTitleLength)] string Title,
	[MaxLength(PageSlugs.MaxLength)] string? Slug,
	List<Block>? Blocks,
	PageKind? Kind = null,
	string? ExternalUrl = null);

/// <summary>
/// A page from an exported page file (frontend <c>lib/pageExport.ts</c>). Always creates a new draft; the slug is
/// deduplicated instead of rejected.
/// </summary>
public record ImportPageRequest(
	[Required, MaxLength(PageTexts.MaxTitleLength)] string Title,
	[MaxLength(PageSlugs.MaxLength)] string? Slug,
	[Required] List<Block> Blocks,
	[MaxLength(PageTexts.MaxMetaTitleLength)] string? MetaTitle,
	[MaxLength(PageTexts.MaxMetaDescriptionLength)] string? MetaDescription,
	[MaxLength(TagLimits.MaxPerPage)] List<string>? Tags,
	Dictionary<string, PageTextTranslation>? Translations = null,
	PageKind? Kind = null,
	Guid? HeroMediaId = null,
	Dictionary<string, string>? Fields = null,
	string? ExternalUrl = null);

/// <summary><see cref="MissingMediaIds"/>: <c>mediaId</c>s in the blocks (and the hero) that this site's media library doesn't have.</summary>
public record ImportPageResult(PageDetail Page, List<Guid> MissingMediaIds);

/// <summary>
/// Partial update: only non-null fields are applied (empty meta strings clear them), all in one transaction.
/// Content fields (title, meta, blocks) only change the working copy, never the live page. <see cref="Status"/>
/// <c>published</c> publishes the working copy as saved by this request (also on a published page: "publish changes"),
/// <c>draft</c> unpublishes. <see cref="Tags"/> replaces the page's tags (normalized: trimmed, lowercase, deduplicated).
/// <see cref="Translations"/> replaces the title/meta translations (working copy, like the other content fields).
/// <see cref="HeroMediaId"/> (posts only): a media id, <c>""</c> removes the hero (working copy).
/// <see cref="Fields"/> replaces the page field values (instance config <c>pageFields</c>; working copy).
/// <see cref="ExternalUrl"/>: another address for an external post (working copy); external posts take no blocks.
/// </summary>
public record UpdatePageRequest(
	[MaxLength(PageTexts.MaxTitleLength)] string? Title,
	[MaxLength(PageSlugs.MaxLength)] string? Slug,
	List<Block>? Blocks,
	[MaxLength(PageTexts.MaxMetaTitleLength)] string? MetaTitle = null,
	[MaxLength(PageTexts.MaxMetaDescriptionLength)] string? MetaDescription = null,
	PageStatus? Status = null,
	[MaxLength(TagLimits.MaxPerPage)] List<string>? Tags = null,
	Dictionary<string, PageTextTranslation>? Translations = null,
	[MaxLength(36)] string? HeroMediaId = null,
	Dictionary<string, string>? Fields = null,
	string? ExternalUrl = null);

/// <summary>A tag in use and how many pages carry it (autocomplete, "popular" suggestions).</summary>
public record TagUsage(string Name, int PageCount);

/// <summary>
/// <see cref="Template"/>: the instance template that renders the page instead of the default layout. Already in the
/// requested language (<see cref="PublicPageService.Localize"/>): no <c>translations</c> anywhere. <see cref="Kind"/> post:
/// rendered with the post layout, <see cref="HeroMediaId"/> its hero (in <see cref="Media"/>). <see cref="Tags"/>: live.
/// <see cref="Fields"/>: the instance's page field values (image fields' media in <see cref="Media"/>).
/// </summary>
public record PublicPage(
	string Title,
	string Slug,
	List<Block> Blocks,
	List<MediaRef> Media,
	DateTimeOffset? PublishedAt,
	string? Template,
	string MetaTitle,
	string MetaDescription,
	PageKind Kind,
	Guid? HeroMediaId,
	List<string> Tags,
	Dictionary<string, string> Fields);

/// <summary>
/// A published post as post lists show it (cards). <see cref="Description"/>: the meta description, else the first
/// paragraph of the text. Newest first. <see cref="ExternalUrl"/>: the card leads there, <c>/{Slug}</c> doesn't exist.
/// </summary>
public record PublicPostSummary(
	string Title,
	string Slug,
	MediaRef? Hero,
	string Description,
	List<string> Tags,
	DateTimeOffset? PublishedAt,
	string? ExternalUrl = null);

/// <summary>
/// Public client state in one response; <see cref="Menu"/> = the main menu, <see cref="Posts"/> = every published post
/// (newest first; post lists filter it).
/// </summary>
public record PublicStateResponse(PublicPage? Page, PublicMenu? Menu, SiteConfigResponse Config,
	List<PublicPostSummary> Posts);
