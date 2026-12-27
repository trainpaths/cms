using System.Text.Json;
using api_backend.Models.Dto;
using api_backend.Models.Pages;
using api_backend.Services.Cms;
using api_backend.Services.Media;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Pages;

/// <summary>
/// What visitors get to see: the live snapshots of published pages, in the visitor's language. Never reads a working copy;
/// writing is <see cref="PageService"/>.
/// </summary>
public class PublicPageService(AppDbContext db, CmsConfig cms)
{
	/// <summary>The live snapshot of a published page (never the working copy), all languages.</summary>
	/// <param name="TagNames">live tags, space-separated (one string_agg column, not a second query)</param>
	public record LivePage(Guid Id, string Slug, string Title, string MetaTitle, string MetaDescription,
		List<Block> Blocks, Dictionary<string, PageTextTranslation> Translations, DateTimeOffset? PublishedAt,
		PageKind Kind = PageKind.Page, Guid? HeroMediaId = null, string TagNames = "",
		Dictionary<string, string>? Fields = null, RichTextNode? RichText = null);

	private IQueryable<LivePage> Live(IQueryable<Page> pages) => pages
		.Where(p => p.Status == PageStatus.Published)
		.Select(p => new LivePage(p.Id, p.Slug, p.PublishedTitle!, p.PublishedMetaTitle, p.PublishedMetaDescription,
			p.PublishedBlocks!, p.PublishedTranslations, p.PublishedAt, p.Kind, p.PublishedHeroMediaId,
			string.Join(" ", p.PageTags.Select(pt => pt.Tag.Name)), p.PublishedFields, p.PublishedRichText));

	/// <param name="lang">language code (unknown/null → default)</param>
	public async Task<PublicPage?> GetPublishedBySlugAsync(string slug, string? lang, CancellationToken ct)
	{
		var normalized = slug.ToLowerInvariant();
		var page = await Live(db.Pages.AsNoTracking().Where(p => p.Slug == normalized)).FirstOrDefaultAsync(ct);
		return page is null
			? null
			: ToPublic(Localize(page, cms.Site.Lang.Resolve(lang), cms.Site.Lang.DefaultCode),
				await MediaService.ResolveRefsAsync(db, page.Blocks,
					PageFieldValues.MediaIds(cms.PageFields, page.HeroMediaId, page.Fields), ct));
	}

	/// <summary>
	/// Published pages among <paramref name="ids"/> (others absent), in each of <paramref name="codes"/>: two queries,
	/// media refs shared.
	/// </summary>
	public async Task<Dictionary<Guid, Dictionary<string, PublicPage>>> GetPublishedByIdsAsync(
		IReadOnlyCollection<Guid> ids, IReadOnlyList<string> codes, CancellationToken ct)
	{
		var list = await Live(db.Pages.AsNoTracking().Where(p => ids.Contains(p.Id))).ToListAsync(ct);
		var mediaIds = list.SelectMany(MediaIds).ToHashSet();
		var media = mediaIds.Count == 0
			? new Dictionary<Guid, MediaRef>()
			: await db.MediaAssets.AsNoTracking()
				.Where(m => mediaIds.Contains(m.Id))
				.ToDictionaryAsync(m => m.Id, MediaService.ToRef, ct);
		var defaultCode = cms.Site.Lang.DefaultCode;
		return list.ToDictionary(p => p.Id, p =>
		{
			var refs = MediaIds(p).Where(media.ContainsKey).Select(id => media[id]).ToList();
			return codes.ToDictionary(code => code, code => ToPublic(Localize(p, code, defaultCode), refs));
		});
	}

	private IEnumerable<Guid> MediaIds(LivePage page) =>
		MediaService.CollectIds(page.Blocks).Concat(PageFieldValues.MediaIds(cms.PageFields, page.HeroMediaId, page.Fields));

	private PublicPage ToPublic(LivePage page, List<MediaRef> media) =>
		new(page.Title, page.Slug, page.Blocks, media, page.PublishedAt, cms.Page(page.Slug)?.Template,
			page.MetaTitle, page.MetaDescription, page.Kind, page.HeroMediaId, Tag.SplitNames(page.TagNames),
			PageFieldValues.Fit(cms.PageFields, page.Fields), page.RichText);

	/// <summary>
	/// Every published post as cards show it, newest first, in each of <paramref name="codes"/>: one query for the
	/// posts (with their live tags), one for the heroes. Description = meta description, else the first
	/// paragraph of the rich text, else the first paragraph block.
	/// </summary>
	public async Task<Dictionary<string, List<PublicPostSummary>>> GetPublishedPostsAsync(IReadOnlyList<string> codes,
		CancellationToken ct)
	{
		// ordered before Live's projection: EF can't translate an order on the projected record
		var posts = await Live(db.Pages.AsNoTracking().Where(p => p.Kind == PageKind.Post)
				.OrderByDescending(p => p.PublishedAt).ThenBy(p => p.Slug))
			.ToListAsync(ct);
		var heroIds = posts.Where(p => p.HeroMediaId is not null).Select(p => p.HeroMediaId!.Value).ToHashSet();
		var heroes = heroIds.Count == 0
			? new Dictionary<Guid, MediaRef>()
			: await db.MediaAssets.AsNoTracking()
				.Where(m => heroIds.Contains(m.Id))
				.ToDictionaryAsync(m => m.Id, MediaService.ToRef, ct);
		var defaultCode = cms.Site.Lang.DefaultCode;
		return codes.ToDictionary(code => code, code => posts.Select(post =>
		{
			var page = Localize(post, code, defaultCode);
			var hero = page.HeroMediaId is { } id ? heroes.GetValueOrDefault(id) : null;
			var description = page.MetaDescription is { Length: > 0 } meta ? meta
				: RichText.FirstParagraph(page.RichText) is { Length: > 0 } text ? text
				: FirstParagraph(page.Blocks);
			return new PublicPostSummary(page.Title, page.Slug, hero, description, Tag.SplitNames(page.TagNames),
				page.PublishedAt);
		}).ToList());
	}

	/// <summary>The first paragraph in the page's Text blocks (named <c>paragraph</c>), depth first; "" when there is none.</summary>
	public static string FirstParagraph(List<Block> blocks)
	{
		foreach (var block in blocks)
		{
			if (block.Name == "paragraph" && block.Attributes.TryGetValue("text", out var text)
				&& RichText.FirstParagraph(text) is { Length: > 0 } value)
				return value;
			if (FirstParagraph(block.InnerBlocks) is { Length: > 0 } inner)
				return inner;
		}
		return "";
	}

	/// <summary>
	/// <paramref name="page"/> in language <paramref name="code"/>: block attributes overlaid with that language's
	/// translations (everything but empty strings: other primitives, rich text documents), title/meta/rich text from its page translation where non-empty, the
	/// default language's everywhere else. Every block's <c>translations</c> is removed (visitors never get other
	/// languages' text); the default (or an unknown) code just strips them.
	/// </summary>
	public static LivePage Localize(LivePage page, string code, string defaultCode)
	{
		var overlay = code != defaultCode;
		var text = overlay ? page.Translations.GetValueOrDefault(code) : null;
		static string Pick(string? translated, string fallback) =>
			string.IsNullOrEmpty(translated) ? fallback : translated;
		return page with
		{
			Title = Pick(text?.Title, page.Title),
			MetaTitle = Pick(text?.MetaTitle, page.MetaTitle),
			MetaDescription = Pick(text?.MetaDescription, page.MetaDescription),
			Blocks = Blocks(page.Blocks),
			RichText = text?.RichText ?? page.RichText,
			Translations = [],
		};

		List<Block> Blocks(List<Block> blocks) => blocks.Select(b =>
		{
			var attributes = new Dictionary<string, JsonElement>(b.Attributes);
			if (overlay && b.Translations?.GetValueOrDefault(code) is { } values)
				foreach (var (key, value) in values)
					if (value.ValueKind != JsonValueKind.String || value.GetString()!.Length > 0)
						attributes[key] = value;
			return new Block { Id = b.Id, Name = b.Name, Attributes = attributes, InnerBlocks = Blocks(b.InnerBlocks) };
		}).ToList();
	}

	/// <summary>The live title in <paramref name="code"/> (menus, footer links): its translation, else the default.</summary>
	public static string LiveTitle(string title, Dictionary<string, PageTextTranslation> translations, string code,
		string defaultCode) =>
		code != defaultCode && translations.GetValueOrDefault(code)?.Title is { Length: > 0 } translated ? translated : title;
}
