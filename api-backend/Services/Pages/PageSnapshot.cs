using api_backend.Models.Pages;
using api_backend.Services.Cms;

namespace api_backend.Services.Pages;

/// <summary>The live copy of a page (<c>Published*</c>) and its working copy.</summary>
public static class PageSnapshot
{
	/// <summary>Copies the working copy into the live one.</summary>
	public static void Publish(Page page)
	{
		page.PublishedTitle = page.Title;
		page.PublishedMetaTitle = page.MetaTitle;
		page.PublishedMetaDescription = page.MetaDescription;
		page.PublishedBlocks = PageBlocks.Clone(page.Blocks);
		page.PublishedTranslations = new(page.Translations);
		page.PublishedHeroMediaId = page.HeroMediaId;
		page.PublishedFields = new(page.Fields);
		page.PublishedExternalUrl = page.ExternalUrl;
		page.PublishedExcerpts = page.Kind == PageKind.Post ? PostExcerpts.From(page.Blocks) : null;
		// every save of a published external post publishes: a corrected typo must not make the card new again
		if (page is not { Status: PageStatus.Published, ExternalUrl: not null, PublishedAt: not null })
			page.PublishedAt = DateTimeOffset.UtcNow;
		page.Status = PageStatus.Published;
	}

	/// <summary>Off the public site; the live copy stays.</summary>
	public static void Unpublish(Page page)
	{
		page.Status = PageStatus.Draft;
		page.PublishedAt = null;
	}

	/// <summary>Working copy = live copy.</summary>
	public static bool Matches(Page p) =>
		p.PublishedBlocks is { } live && p.Title == p.PublishedTitle && p.MetaTitle == p.PublishedMetaTitle
		&& p.HeroMediaId == p.PublishedHeroMediaId && PageFieldValues.Same(p.Fields, p.PublishedFields)
		&& p.MetaDescription == p.PublishedMetaDescription && p.ExternalUrl == p.PublishedExternalUrl
		&& p.Translations.Count == p.PublishedTranslations.Count
		&& p.Translations.All(t => p.PublishedTranslations.GetValueOrDefault(t.Key) == t.Value)
		&& PageBlocks.Same(p.Blocks, live);

	/// <summary>What menus and footers of other pages show of a live page: slug and title in every language.</summary>
	public static (string Slug, string? Title, string TranslatedTitles) LiveName(Page page) =>
		(page.Slug, page.PublishedTitle, string.Join('|', page.PublishedTranslations.Where(t => t.Value.Title.Length > 0)
			.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"{t.Key}={t.Value.Title}")));
}
