using System.Text.Json.Serialization;
using api_backend.Models.Auth;

namespace api_backend.Models.Pages;

// lowercase on the wire and in OpenAPI (string union in the generated TS client)
[JsonConverter(typeof(JsonStringEnumConverter<PageStatus>))]
public enum PageStatus
{
	[JsonStringEnumMemberName("draft")] Draft,
	[JsonStringEnumMemberName("published")] Published,
}

/// <summary>
/// <c>post</c>: a page with the fixed post layout (hero image, title, date, tags, text) that the site's post lists show.
/// Same slug namespace, draft/live, tags and translations as any page; set on create, never changed.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<PageKind>))]
public enum PageKind
{
	[JsonStringEnumMemberName("page")] Page,
	[JsonStringEnumMemberName("post")] Post,
}

/// <summary>
/// A CMS page: metadata in columns, the block tree in a single <c>jsonb</c> column.
/// Two copies of the content (title, meta, blocks): the working copy the editor saves, and the <c>Published*</c>
/// snapshot that publishing copies it into. The public site only ever reads the snapshot, at <c>/{Slug}</c> (slug and
/// tags have no snapshot: they are live).
/// </summary>
public class Page
{
	public Guid Id { get; set; } = Guid.NewGuid();

	public required string Title { get; set; }
	public required string Slug { get; set; }
	public PageStatus Status { get; set; } = PageStatus.Draft;
	public PageKind Kind { get; set; } = PageKind.Page;

	/// <summary>Browser-tab / search title, shown as "{MetaTitle} - {firm name}"; empty = the firm name alone.</summary>
	public string MetaTitle { get; set; } = "";
	/// <summary>Search / link-preview description; empty = the first paragraph.</summary>
	public string MetaDescription { get; set; } = "";

	public List<Block> Blocks { get; set; } = new();
	/// <summary>Title/meta per language code (the columns above are the default language's).</summary>
	public Dictionary<string, PageTextTranslation> Translations { get; set; } = new();
	/// <summary>Blocks at all depths; kept in sync with <see cref="Blocks"/> so lists don't read the tree.</summary>
	public int BlockCount { get; set; }
	public List<PageTag> PageTags { get; set; } = new();
	/// <summary>Post hero image (media id, working copy); null = none. Pages never have one.</summary>
	public Guid? HeroMediaId { get; set; }
	/// <summary>Footer variant key (instance config <c>footers</c>); <c>""</c> = the site's default for the page's kind.</summary>
	public string FooterVariant { get; set; } = "";
	/// <summary>Overrides of the site-wide footer values: variant key → field key → value (filled ones only).</summary>
	public Dictionary<string, Dictionary<string, string>> FooterValues { get; set; } = new();

	/// <summary>Live copy of <see cref="Title"/>; null = never published. Kept on unpublish.</summary>
	public string? PublishedTitle { get; set; }
	public string PublishedMetaTitle { get; set; } = "";
	public string PublishedMetaDescription { get; set; } = "";
	public List<Block>? PublishedBlocks { get; set; }
	public Dictionary<string, PageTextTranslation> PublishedTranslations { get; set; } = new();
	public Guid? PublishedHeroMediaId { get; set; }
	public string PublishedFooterVariant { get; set; } = "";
	public Dictionary<string, Dictionary<string, string>> PublishedFooterValues { get; set; } = new();
	/// <summary>Published and the working copy differs from the snapshot; kept on every write so lists don't compare trees.</summary>
	public bool HasUnpublishedChanges { get; set; }

	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
	public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
	public DateTimeOffset? PublishedAt { get; set; }

	public Guid? CreatedById { get; set; }
	public Staff? CreatedBy { get; set; }
	public Guid? UpdatedById { get; set; }
	public Staff? UpdatedBy { get; set; }
}

/// <summary>
/// A page's title and meta in one language; empty = untranslated (the default language's value applies).
/// <see cref="Sources"/>: editor hashes of the default texts they were translated from (outdated check; never public).
/// </summary>
public record PageTextTranslation(string Title = "", string MetaTitle = "", string MetaDescription = "",
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PageTextSources? Sources = null);

/// <summary>Per field: hash of the default text a translation was made from; "" = none recorded.</summary>
public record PageTextSources(string Title = "", string MetaTitle = "", string MetaDescription = "");
