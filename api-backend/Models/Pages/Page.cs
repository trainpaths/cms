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

	/// <summary>Browser-tab / search title, shown as "{MetaTitle} | {firm name}"; empty = the page title is used (home: the firm name alone).</summary>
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
	/// <summary>
	/// External post: a card in the post lists that leads to this address, without a page of its own (working copy). Set on create:
	/// a normal post stays null, an external one never becomes null. Its slug is only an internal name.
	/// </summary>
	public string? ExternalUrl { get; set; }
	/// <summary>Values of the instance's page fields (<c>pageFields</c>), filled ones only (working copy).</summary>
	public Dictionary<string, string> Fields { get; set; } = new();

	/// <summary>Live copy of <see cref="Title"/>; null = never published. Kept on unpublish.</summary>
	public string? PublishedTitle { get; set; }
	public string PublishedMetaTitle { get; set; } = "";
	public string PublishedMetaDescription { get; set; } = "";
	public List<Block>? PublishedBlocks { get; set; }
	public Dictionary<string, PageTextTranslation> PublishedTranslations { get; set; } = new();
	public Guid? PublishedHeroMediaId { get; set; }
	public string? PublishedExternalUrl { get; set; }
	public Dictionary<string, string> PublishedFields { get; set; } = new();
	/// <summary>Posts: first paragraph of <see cref="PublishedBlocks"/> per language (<c>PostExcerpts</c>), so post lists don't read the tree; null on pages.</summary>
	public Dictionary<string, string>? PublishedExcerpts { get; set; }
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

public static class PageQueries
{
	/// <summary>The pages visitors can open at <c>/{slug}</c>: published, and not an external post.</summary>
	public static IQueryable<Page> WithPublicPage(this IQueryable<Page> pages) =>
		pages.Where(p => p.Status == PageStatus.Published && p.ExternalUrl == null);
}

/// <summary>
/// A page's title and meta in one language; empty = untranslated (the default language's value applies).
/// <see cref="Sources"/>: editor hashes of the default texts they were translated from (outdated check; never public).
/// </summary>
public record PageTextTranslation(string Title = "", string MetaTitle = "", string MetaDescription = "",
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PageTextSources? Sources = null);

/// <summary>Per field: hash of the default text a translation was made from; "" = none recorded.</summary>
public record PageTextSources(string Title = "", string MetaTitle = "", string MetaDescription = "");
