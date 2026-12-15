using System.ComponentModel.DataAnnotations;
using api_backend.Models.Pages;
using api_backend.Models.Site;
using api_backend.Services.Pages;

// Media: the assets referenced by `mediaId` block attributes, so the page renders without extra requests.

namespace api_backend.Models.Dto;

/// <summary><see cref="HasUnpublishedChanges"/>: published, and the saved copy differs from the live one.</summary>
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
	PageKind Kind);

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
	PageFooter Footer);

/// <summary>
/// A page's footer: <see cref="Variant"/> = a footer key of the instance config, <c>""</c> = the site's default for
/// the page's kind; <see cref="Values"/> = its overrides of the site-wide footer values (variant → field → value,
/// filled ones only; image values are media ids, in the page's media).
/// </summary>
public record PageFooter(
	[MaxLength(ConfigLimits.MaxKeyLength)] string Variant,
	Dictionary<string, Dictionary<string, string>> Values);

/// <summary>Slug is generated from the title when omitted. <see cref="Kind"/>: page (default) or post, fixed afterwards.</summary>
public record CreatePageRequest(
	[Required, MaxLength(200)] string Title,
	[MaxLength(100)] string? Slug,
	List<Block>? Blocks,
	PageKind? Kind = null);

/// <summary>
/// A page from an exported page file (frontend <c>lib/pageExport.ts</c>). Always creates a new draft; the slug is
/// deduplicated instead of rejected.
/// </summary>
public record ImportPageRequest(
	[Required, MaxLength(200)] string Title,
	[MaxLength(100)] string? Slug,
	[Required] List<Block> Blocks,
	[MaxLength(PageService.MaxMetaTitleLength)] string? MetaTitle,
	[MaxLength(PageService.MaxMetaDescriptionLength)] string? MetaDescription,
	[MaxLength(TagLimits.MaxPerPage)] List<string>? Tags,
	Dictionary<string, PageTextTranslation>? Translations = null,
	PageKind? Kind = null,
	Guid? HeroMediaId = null,
	PageFooter? Footer = null);

/// <summary><see cref="MissingMediaIds"/>: <c>mediaId</c>s in the blocks (and the hero) that this site's media library doesn't have.</summary>
public record ImportPageResult(PageDetail Page, List<Guid> MissingMediaIds);

/// <summary>
/// Partial update: only non-null fields are applied (empty meta strings clear them), all in one transaction.
/// Content fields (title, meta, blocks) only change the working copy, never the live page. <see cref="Status"/>
/// <c>published</c> publishes the working copy as saved by this request (also on a published page: "publish changes"),
/// <c>draft</c> unpublishes. <see cref="Tags"/> replaces the page's tags (normalized: trimmed, lowercase, deduplicated).
/// <see cref="Translations"/> replaces the title/meta translations (working copy, like the other content fields).
/// <see cref="HeroMediaId"/> (posts only): a media id, <c>""</c> removes the hero (working copy).
/// <see cref="Footer"/> replaces the page's footer choice and overrides (working copy).
/// </summary>
public record UpdatePageRequest(
	[MaxLength(PageService.MaxTitleLength)] string? Title,
	[MaxLength(PageService.MaxSlugLength)] string? Slug,
	List<Block>? Blocks,
	[MaxLength(PageService.MaxMetaTitleLength)] string? MetaTitle = null,
	[MaxLength(PageService.MaxMetaDescriptionLength)] string? MetaDescription = null,
	PageStatus? Status = null,
	[MaxLength(TagLimits.MaxPerPage)] List<string>? Tags = null,
	Dictionary<string, PageTextTranslation>? Translations = null,
	[MaxLength(36)] string? HeroMediaId = null,
	PageFooter? Footer = null);

/// <summary>A tag in use and how many pages carry it (autocomplete, "popular" suggestions).</summary>
public record TagUsage(string Name, int PageCount);

/// <summary>
/// <see cref="Template"/>: the instance template that renders the page instead of the default layout. Already in the
/// requested language (<see cref="PageService.Localize"/>): no <c>translations</c> anywhere. <see cref="Kind"/> post:
/// rendered with the post layout, <see cref="HeroMediaId"/> its hero (in <see cref="Media"/>). <see cref="Tags"/>: live.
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
	PageFooter Footer);

/// <summary>
/// A published post as post lists show it (cards). <see cref="Description"/>: the meta description, else the first
/// paragraph. Newest first.
/// </summary>
public record PublicPostSummary(
	string Title,
	string Slug,
	MediaRef? Hero,
	string Description,
	List<string> Tags,
	DateTimeOffset? PublishedAt);

/// <summary>
/// Public client state in one response; <see cref="Menu"/> = the main menu, <see cref="Posts"/> = every published post
/// (newest first; post lists filter it).
/// </summary>
public record PublicStateResponse(PublicPage? Page, PublicMenu? Menu, SiteConfigResponse Config,
	List<PublicPostSummary> Posts);
