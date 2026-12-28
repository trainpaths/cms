using api_backend.Models.Dto;
using api_backend.Models.Pages;
using api_backend.Services.Cms;
using api_backend.Services.Media;
using api_backend.Services.Newsletter;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Pages;

/// <summary>
/// What a write did to the public site. <see cref="StatusChanged"/>: published or unpublished.
/// <see cref="LiveChanged"/>: the live page changed while staying published (publish changes, slug).
/// <see cref="LiveRenamed"/>: its live title or slug changed (menus + footer links on every page show those).
/// <see cref="PostsChanged"/>: a post list on any page may show it differently (a post published/unpublished, its live
/// content, slug or tags changed while published).
/// </summary>
public record PageUpdate(PageSummary Page, bool StatusChanged, bool LiveChanged, bool LiveRenamed, bool PostsChanged);

/// <summary>
/// Page CRUD and publishing for the admin. The rules of the parts: <see cref="PageSlugs"/>, <see cref="PageBlocks"/>,
/// <see cref="PageTexts"/>, <see cref="PageTagging"/>, <see cref="PageSnapshot"/> (working copy → live copy). Pages declared
/// in the instance config (<see cref="CmsConfig"/>) can be locked (fixed slug, undeletable) and template-rendered; those
/// flags are looked up by slug, not stored. What visitors read: <see cref="PublicPageService"/>.
/// </summary>
public class PageService(AppDbContext db, CmsConfig cms)
{
	private const string HeroOnPostsOnly = "Only posts have a hero image.";
	private const string LinkOnPostsOnly = "Only posts can be external.";
	private const string NoBlocks = "An external post has no content of its own.";

	public async Task<List<PageSummary>> ListAsync(CancellationToken ct)
	{
		// no Blocks (up to 2 MB each): the stored BlockCount instead
		var pages = await db.Pages.AsNoTracking()
			.OrderByDescending(p => p.UpdatedAt)
			.Select(p => new
			{
				p.Id, p.Title, p.Slug, p.Status, p.BlockCount, p.CreatedAt, p.UpdatedAt, p.PublishedAt,
				p.HasUnpublishedChanges, p.Kind, p.ExternalUrl,
				Tags = p.PageTags.Select(pt => pt.Tag.Name).OrderBy(n => n).ToList(),
			})
			.ToListAsync(ct);
		// Locked + Editable after materializing: cms.Page(slug) isn't SQL
		return pages.Select(p => new PageSummary(p.Id, p.Title, p.Slug, p.Status, p.Tags, p.BlockCount, p.CreatedAt,
			p.UpdatedAt, p.PublishedAt, p.HasUnpublishedChanges, cms.Page(p.Slug) is { IsLocked: true },
			cms.Page(p.Slug) is not { Editable: false }, p.Kind, p.ExternalUrl)).ToList();
	}

	public async Task<PageDetail?> GetAsync(Guid id, CancellationToken ct)
	{
		// tags as one string_agg column, not a second query (tags never contain whitespace). No published snapshot:
		// the editor works on the working copy (a second block tree of up to 2 MB)
		var row = await db.Pages.AsNoTracking()
			.Where(p => p.Id == id)
			.Select(p => new
			{
				Page = new Page
				{
					Id = p.Id,
					Title = p.Title,
					Slug = p.Slug,
					Status = p.Status,
					Kind = p.Kind,
					HeroMediaId = p.HeroMediaId,
					ExternalUrl = p.ExternalUrl,
					Fields = p.Fields,
					MetaTitle = p.MetaTitle,
					MetaDescription = p.MetaDescription,
					Blocks = p.Blocks,
					Translations = p.Translations,
					CreatedAt = p.CreatedAt,
					UpdatedAt = p.UpdatedAt,
					PublishedAt = p.PublishedAt,
					HasUnpublishedChanges = p.HasUnpublishedChanges,
				},
				Tags = string.Join(" ", p.PageTags.Select(pt => pt.Tag.Name)),
			})
			.FirstOrDefaultAsync(ct);
		return row is null ? null : await ToDetailAsync(row.Page, Tag.SplitNames(row.Tags), ct);
	}

	public Task<ServiceResult<PageDetail>> CreateAsync(CreatePageRequest req, Guid staffId, CancellationToken ct) =>
		db.RetryLostRaceAsync(() => TryCreateAsync(req, staffId, ct));

	private async Task<ServiceResult<PageDetail>> TryCreateAsync(CreatePageRequest req, Guid staffId, CancellationToken ct)
	{
		var title = req.Title.Trim();
		if (title.Length == 0)
			return ServiceResult.Invalid("Title is required.");

		var blocks = req.Blocks ?? [];
		if (PageBlocks.Validate(blocks) is { } blockError)
			return ServiceResult.Invalid(blockError);
		var (externalUrl, linkError) = ValidateLink(req.ExternalUrl, req.Kind, blocks);
		if (linkError is not null)
			return ServiceResult.Invalid(linkError);

		string slug;
		if (string.IsNullOrWhiteSpace(req.Slug))
		{
			slug = await PageSlugs.UniqueAsync(db, cms, ExternalLinks.SlugSource(title, externalUrl), ct);
		}
		else
		{
			slug = req.Slug.Trim().ToLowerInvariant();
			if (PageSlugs.Validate(slug, cms) is { } slugError)
				return ServiceResult.Invalid(slugError);
			if (await db.Pages.AnyAsync(p => p.Slug == slug, ct))
				return ServiceResult.Conflict($"Slug '{slug}' is already in use.");
		}

		var page = new Page
		{
			Title = title,
			Slug = slug,
			Kind = req.Kind ?? PageKind.Page,
			ExternalUrl = externalUrl,
			Blocks = blocks,
			BlockCount = PageBlocks.Count(blocks),
			CreatedById = staffId,
			UpdatedById = staffId,
		};
		db.Pages.Add(page);
		await db.SaveChangesAsync(ct);
		return ServiceResult.Ok(await ToDetailAsync(page, [], ct));
	}

	/// <summary>
	/// Creates a draft page from an exported page file. Never overwrites: a taken (or reserved) slug gets a
	/// <c>-2</c>, <c>-3</c>... suffix. Media is referenced by id; ids unknown to this site are reported, not rejected.
	/// </summary>
	public async Task<ServiceResult<ImportPageResult>> ImportAsync(ImportPageRequest req, Guid staffId, CancellationToken ct)
	{
		var title = req.Title.Trim();
		if (title.Length == 0)
			return ServiceResult.Invalid("Title is required.");
		if (PageTexts.ValidateMeta(req.MetaTitle, req.MetaDescription) is { } metaError)
			return ServiceResult.Invalid(metaError);
		if (PageBlocks.Validate(req.Blocks) is { } blockError)
			return ServiceResult.Invalid(blockError);
		var (tagNames, tagError) = PageTagging.Normalize(req.Tags ?? []);
		if (tagError is not null)
			return ServiceResult.Invalid(tagError);
		var (translations, translationError) = PageTexts.NormalizeTranslations(req.Translations ?? []);
		if (translationError is not null)
			return ServiceResult.Invalid(translationError);
		var kind = req.Kind ?? PageKind.Page;
		if (req.HeroMediaId is not null && kind != PageKind.Post)
			return ServiceResult.Invalid(HeroOnPostsOnly);
		var (externalUrl, linkError) = ValidateLink(req.ExternalUrl, kind, req.Blocks);
		if (linkError is not null)
			return ServiceResult.Invalid(linkError);
		// another site's fields may not exist here: fitted away, not rejected
		var (fields, fieldError) = PageFieldValues.Normalize(cms.PageFields,
			(req.Fields ?? []).Where(f => cms.PageFields.Any(d => d.Key == f.Key)).ToDictionary());
		if (fieldError is not null)
			return ServiceResult.Invalid(fieldError);

		var detail = await CreateDraftAsync(new Draft
		{
			Title = title,
			SlugSource = string.IsNullOrWhiteSpace(req.Slug) ? title : req.Slug,
			Kind = kind,
			Blocks = req.Blocks,
			MetaTitle = req.MetaTitle?.Trim() ?? "",
			MetaDescription = req.MetaDescription?.Trim() ?? "",
			Translations = translations,
			Tags = tagNames,
			HeroMediaId = req.HeroMediaId,
			Fields = fields!,
			ExternalUrl = externalUrl,
		}, staffId, ct);
		var found = detail.Media.Select(m => m.Id).ToHashSet();
		var referenced = MediaService.CollectIds(req.Blocks);
		referenced.UnionWith(PageFieldValues.MediaIds(cms.PageFields, req.HeroMediaId, fields));
		var missing = referenced.Where(id => !found.Contains(id)).ToList();
		return ServiceResult.Ok(new ImportPageResult(detail, missing));
	}

	/// <summary>A draft copy: "{title} (copy)", a free variant of the slug, same kind, blocks, hero, meta, translations and tags.</summary>
	public async Task<ServiceResult<PageDetail>> DuplicateAsync(Guid id, Guid staffId, CancellationToken ct)
	{
		var source = await db.Pages.AsNoTracking()
			.Where(p => p.Id == id)
			.Select(p => new { Page = p, Tags = string.Join(" ", p.PageTags.Select(pt => pt.Tag.Name)) })
			.FirstOrDefaultAsync(ct);
		if (source is null)
			return ServiceResult.NotFound;
		var page = source.Page;
		const string suffix = " (copy)";
		var title = page.Title + suffix;
		if (title.Length > PageTexts.MaxTitleLength)
			title = page.Title[..(PageTexts.MaxTitleLength - suffix.Length)].TrimEnd() + suffix;
		return ServiceResult.Ok(await CreateDraftAsync(new Draft
		{
			Title = title,
			SlugSource = page.Slug,
			Kind = page.Kind,
			Blocks = page.Blocks,
			MetaTitle = page.MetaTitle,
			MetaDescription = page.MetaDescription,
			Translations = page.Translations,
			Tags = Tag.SplitNames(source.Tags),
			HeroMediaId = page.HeroMediaId,
			Fields = new(page.Fields),
			ExternalUrl = page.ExternalUrl,
		}, staffId, ct));
	}

	/// <summary>Content of a new draft (import, duplicate), valid already. Its slug: a free variant of <see cref="SlugSource"/>.</summary>
	private sealed record Draft
	{
		public required string Title { get; init; }
		public required string SlugSource { get; init; }
		public required PageKind Kind { get; init; }
		public required List<Block> Blocks { get; init; }
		public required string MetaTitle { get; init; }
		public required string MetaDescription { get; init; }
		public required Dictionary<string, PageTextTranslation> Translations { get; init; }
		public required List<string> Tags { get; init; }
		public required Guid? HeroMediaId { get; init; }
		public required Dictionary<string, string> Fields { get; init; }
		public required string? ExternalUrl { get; init; }
	}

	private Task<PageDetail> CreateDraftAsync(Draft draft, Guid staffId, CancellationToken ct) =>
		db.RetryLostRaceAsync(async () =>
		{
			var page = new Page
			{
				Title = draft.Title,
				Slug = await PageSlugs.UniqueAsync(db, cms, ExternalLinks.SlugSource(draft.SlugSource, draft.ExternalUrl), ct),
				Kind = draft.Kind,
				HeroMediaId = draft.HeroMediaId,
				Fields = draft.Fields,
				ExternalUrl = draft.ExternalUrl,
				Blocks = draft.Blocks,
				Translations = draft.Translations,
				BlockCount = PageBlocks.Count(draft.Blocks),
				MetaTitle = draft.MetaTitle,
				MetaDescription = draft.MetaDescription,
				CreatedById = staffId,
				UpdatedById = staffId,
			};
			db.Pages.Add(page);
			if (draft.Tags.Count > 0)
				foreach (var tag in await PageTagging.LoadOrCreateAsync(db, draft.Tags, ct))
					page.PageTags.Add(new PageTag { Page = page, Tag = tag });
			await db.SaveChangesAsync(ct);
			return await ToDetailAsync(page, draft.Tags.Order(StringComparer.Ordinal).ToList(), ct);
		});

	/// <summary>
	/// Partial update of everything an editor writes (content, meta, slug, status, tags) in one SaveChanges. Everything
	/// is validated before anything changes. Content goes to the working copy only; status <c>published</c> then copies
	/// it to the live snapshot (also when already published), <c>draft</c> unpublishes (the snapshot stays). Tags alone
	/// don't bump <c>UpdatedAt</c>: tagging isn't a content edit, and the pages list sorts by it.
	/// </summary>
	public Task<ServiceResult<PageUpdate>> UpdateAsync(Guid id, UpdatePageRequest req, Guid staffId, CancellationToken ct) =>
		db.RetryLostRaceAsync(() => TryUpdateAsync(id, req, staffId, ct));

	private async Task<ServiceResult<PageUpdate>> TryUpdateAsync(Guid id, UpdatePageRequest req, Guid staffId,
		CancellationToken ct)
	{
		var page = await db.Pages.FirstOrDefaultAsync(p => p.Id == id, ct);
		if (page is null)
			return ServiceResult.NotFound;
		// response tag names + diff base for a tag write
		var pageTags = await db.PageTags.Include(pt => pt.Tag).Where(pt => pt.PageId == id).ToListAsync(ct);
		var validated = await ValidateAsync(page, req, ct);
		if (validated.Failure is { } failure)
			return failure;
		var changes = validated.Value!;

		var (wasPublished, oldName) = (page.Status == PageStatus.Published, PageSnapshot.LiveName(page));
		changes.ApplyTo(page);
		var publish = req.Status == PageStatus.Published;
		var unpublish = req.Status == PageStatus.Draft && wasPublished;
		// never published before: the newsletter announces it
		var announce = publish && page is { PublishedTitle: null, Kind: PageKind.Post }
			&& cms.Newsletter is { Enabled: true, PostEmails: true };
		if (publish)
			PageSnapshot.Publish(page);
		else if (unpublish)
			PageSnapshot.Unpublish(page);

		var contentOrStatus = changes.HasContent || publish || unpublish;
		if (contentOrStatus)
			page.HasUnpublishedChanges = page.Status == PageStatus.Published && !PageSnapshot.Matches(page);
		if (contentOrStatus || changes.Slug is not null)
		{
			page.UpdatedAt = DateTimeOffset.UtcNow;
			page.UpdatedById = staffId;
		}
		var (tagsAdded, tagsRemoved) = changes.Tags is { } names
			? await SetTagsAsync(page, pageTags, names, ct)
			: (false, false);

		await SaveAsync(page, announce, ct);
		if (tagsRemoved)
			await PageTagging.DeleteUnusedAsync(db, ct);

		var tags = (changes.Tags ?? pageTags.Select(pt => pt.Tag.Name)).Order(StringComparer.Ordinal).ToList();
		var name = PageSnapshot.LiveName(page);
		var live = page.Status == PageStatus.Published;
		var statusChanged = live != wasPublished;
		var liveChanged = live && (publish || name.Slug != oldName.Slug);
		var postsChanged = page.Kind == PageKind.Post
			&& (statusChanged || liveChanged || (live && (tagsAdded || tagsRemoved)));
		return ServiceResult.Ok(new PageUpdate(ToSummary(page, tags), statusChanged, liveChanged,
			LiveRenamed: live && name != oldName, postsChanged));
	}

	/// <summary>An <see cref="UpdatePageRequest"/> once valid: trimmed and normalized, null = not sent.</summary>
	private sealed record Changes
	{
		public string? Title { get; init; }
		public string? Slug { get; init; }
		public string? MetaTitle { get; init; }
		public string? MetaDescription { get; init; }
		public List<Block>? Blocks { get; init; }
		public Dictionary<string, PageTextTranslation>? Translations { get; init; }
		public List<string>? Tags { get; init; }
		/// <summary>Sent; <see cref="Hero"/> null then removes it.</summary>
		public bool HasHero { get; init; }
		public Guid? Hero { get; init; }
		public Dictionary<string, string>? Fields { get; init; }
		public string? ExternalUrl { get; init; }

		/// <summary>Anything of the working copy (slug and tags are live).</summary>
		public bool HasContent => HasHero || Title is not null || MetaTitle is not null || MetaDescription is not null
			|| Blocks is not null || Translations is not null || Fields is not null
			|| ExternalUrl is not null;

		/// <summary>All but the tags (rows of their own).</summary>
		public void ApplyTo(Page page)
		{
			page.Title = Title ?? page.Title;
			page.Slug = Slug ?? page.Slug;
			page.MetaTitle = MetaTitle ?? page.MetaTitle;
			page.MetaDescription = MetaDescription ?? page.MetaDescription;
			page.Translations = Translations ?? page.Translations;
			page.Fields = Fields ?? page.Fields;
			page.ExternalUrl = ExternalUrl ?? page.ExternalUrl;
			if (HasHero)
				page.HeroMediaId = Hero;
			if (Blocks is not null)
			{
				page.Blocks = Blocks;
				page.BlockCount = PageBlocks.Count(Blocks);
			}
		}
	}

	private async Task<ServiceResult<Changes>> ValidateAsync(Page page, UpdatePageRequest req, CancellationToken ct)
	{
		var config = cms.Page(page.Slug);

		var title = req.Title?.Trim();
		if (title is { Length: 0 })
			return ServiceResult.Invalid("Title cannot be empty.");

		var slug = req.Slug?.Trim().ToLowerInvariant();
		if (slug is not null)
		{
			if (PageSlugs.Validate(slug, cms) is { } slugError)
				return ServiceResult.Invalid(slugError);
			if (slug != page.Slug && config is { IsLocked: true })
				return ServiceResult.Invalid("This page's slug is fixed by the site configuration.");
			if (slug != page.Slug && await db.Pages.AnyAsync(p => p.Slug == slug, ct))
				return ServiceResult.Conflict($"Slug '{slug}' is already in use.");
		}

		if (PageTexts.ValidateMeta(req.MetaTitle, req.MetaDescription) is { } metaError)
			return ServiceResult.Invalid(metaError);

		if (req.Blocks is not null)
		{
			if (config is { Editable: false })
				return ServiceResult.Invalid("This page's content comes from its template.");
			if (PageBlocks.Validate(req.Blocks) is { } blockError)
				return ServiceResult.Invalid(blockError);
		}

		Dictionary<string, PageTextTranslation>? translations = null;
		if (req.Translations is not null)
		{
			(translations, var translationError) = PageTexts.NormalizeTranslations(req.Translations);
			if (translationError is not null)
				return ServiceResult.Invalid(translationError);
		}

		List<string>? tags = null;
		if (req.Tags is not null)
		{
			(tags, var tagError) = PageTagging.Normalize(req.Tags);
			if (tagError is not null)
				return ServiceResult.Invalid(tagError);
		}

		Guid? hero = null;
		if (req.HeroMediaId is not null && page.Kind != PageKind.Post)
			return ServiceResult.Invalid(HeroOnPostsOnly);
		// "" removes it
		if (req.HeroMediaId is { Length: > 0 } heroId)
		{
			if (!Guid.TryParse(heroId, out var parsed))
				return ServiceResult.Invalid("Hero image must be a media id.");
			hero = parsed;
		}

		Dictionary<string, string>? fields = null;
		if (req.Fields is not null)
		{
			(fields, var fieldError) = PageFieldValues.Normalize(cms.PageFields, req.Fields);
			if (fieldError is not null)
				return ServiceResult.Invalid(fieldError);
		}

		string? externalUrl = null;
		if (page.ExternalUrl is not null && req.Blocks is { Count: > 0 })
			return ServiceResult.Invalid(NoBlocks);
		if (req.ExternalUrl is not null)
		{
			// lists, renders and links rely on it: external or not is decided on create
			if (page.ExternalUrl is null)
				return ServiceResult.Invalid("Only a post created as external has a link.");
			(externalUrl, var linkError) = ExternalLinks.Normalize(req.ExternalUrl);
			if (linkError is not null)
				return ServiceResult.Invalid(linkError);
		}

		return ServiceResult.Ok(new Changes
		{
			Title = title,
			Slug = slug,
			MetaTitle = req.MetaTitle?.Trim(),
			MetaDescription = req.MetaDescription?.Trim(),
			Blocks = req.Blocks,
			Translations = translations,
			Tags = tags,
			HasHero = req.HeroMediaId is not null,
			Hero = hero,
			Fields = fields,
			ExternalUrl = externalUrl,
		});
	}

	/// <summary>The link of a post to create; null = a normal post or page.</summary>
	private static (string? Value, string? Error) ValidateLink(string? url, PageKind? kind, List<Block> blocks)
	{
		if (url is null)
			return (null, null);
		if (kind != PageKind.Post)
			return (null, LinkOnPostsOnly);
		return blocks.Count > 0 ? (null, NoBlocks) : ExternalLinks.Normalize(url);
	}

	/// <summary>Tracks the difference to <paramref name="current"/>; the caller saves.</summary>
	private async Task<(bool Added, bool Removed)> SetTagsAsync(Page page, List<PageTag> current, List<string> names,
		CancellationToken ct)
	{
		var removed = current.Where(pt => !names.Contains(pt.Tag.Name)).ToList();
		db.PageTags.RemoveRange(removed);
		var added = names.Where(n => current.All(pt => pt.Tag.Name != n)).ToList();
		if (added.Count > 0)
			foreach (var tag in await PageTagging.LoadOrCreateAsync(db, added, ct))
				db.PageTags.Add(new PageTag { PageId = page.Id, Tag = tag });
		return (added.Count > 0, removed.Count > 0);
	}

	/// <param name="announce">queue the post for the newsletter, together with the publish or not at all</param>
	private async Task SaveAsync(Page page, bool announce, CancellationToken ct)
	{
		if (!announce)
		{
			await db.SaveChangesAsync(ct);
			return;
		}
		await using var transaction = await db.Database.BeginTransactionAsync(ct);
		await db.SaveChangesAsync(ct);
		await NewsletterSql.AnnouncePostAsync(db, page.Id, ct);
		await transaction.CommitAsync(ct);
	}

	public async Task<ServiceResult<bool>> DeleteAsync(Guid id, CancellationToken ct)
	{
		var page = await db.Pages.AsNoTracking()
			.Where(p => p.Id == id)
			.Select(p => new { p.Slug, HasTags = p.PageTags.Any() })
			.FirstOrDefaultAsync(ct);
		if (page is null)
			return ServiceResult.NotFound;
		if (cms.Page(page.Slug) is { IsLocked: true })
			return ServiceResult.Invalid("This page is part of the site configuration and can't be deleted.");
		// page_tags + rendered_pages cascade in Postgres
		if (await db.Pages.Where(p => p.Id == id).ExecuteDeleteAsync(ct) == 0)
			return ServiceResult.NotFound;
		if (page.HasTags)
			await PageTagging.DeleteUnusedAsync(db, ct);
		return ServiceResult.Ok(true);
	}

	private PageSummary ToSummary(Page p, List<string> tags) =>
		new(p.Id, p.Title, p.Slug, p.Status, tags, p.BlockCount, p.CreatedAt, p.UpdatedAt, p.PublishedAt,
			p.HasUnpublishedChanges, cms.Page(p.Slug) is { IsLocked: true }, cms.Page(p.Slug) is not { Editable: false }, p.Kind,
			p.ExternalUrl);

	/// <param name="tags">sorted names (every caller knows them: no tags query)</param>
	private async Task<PageDetail> ToDetailAsync(Page p, List<string> tags, CancellationToken ct)
	{
		var config = cms.Page(p.Slug);
		return new(p.Id, p.Title, p.Slug, p.Status, tags,
			p.Blocks, await MediaService.ResolveRefsAsync(db, p.Blocks,
				PageFieldValues.MediaIds(cms.PageFields, p.HeroMediaId, p.Fields), ct),
			p.CreatedAt, p.UpdatedAt, p.PublishedAt, p.HasUnpublishedChanges, config?.Template,
			config?.IsLocked ?? false, config?.Editable ?? true, p.MetaTitle, p.MetaDescription, p.Translations, p.Kind,
			p.HeroMediaId, PageFieldValues.Fit(cms.PageFields, p.Fields), p.ExternalUrl);
	}
}
