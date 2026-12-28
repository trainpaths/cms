using api_backend.Models.Pages;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Pages;

/// <summary>
/// The first paragraph of a live post per language (<see cref="Page.PublishedExcerpts"/>), written on publish: post
/// lists show it and never load the block trees.
/// </summary>
public static class PostExcerpts
{
	/// <summary>Key of the default language's text; a language without translated blocks has no entry and shows this one.</summary>
	private const string Default = "";

	/// <summary>The same as a meta description, which a card shows instead when the post has one.</summary>
	public const int MaxLength = PageService.MaxMetaDescriptionLength;

	public static Dictionary<string, string> From(List<Block> blocks)
	{
		var codes = new HashSet<string>();
		Collect(blocks);
		var excerpts = codes.ToDictionary(code => code,
			code => PublicPageService.FirstParagraph(PublicPageService.LocalizeBlocks(blocks, code)));
		excerpts[Default] = PublicPageService.FirstParagraph(blocks);
		return excerpts;

		void Collect(List<Block> level)
		{
			foreach (var block in level)
			{
				codes.UnionWith(block.Translations?.Keys ?? Enumerable.Empty<string>());
				Collect(block.InnerBlocks);
			}
		}
	}

	/// <summary>
	/// Text for a post card, cut to <see cref="MaxLength"/> (on reading: covers the ones stored before the limit too).
	/// </summary>
	/// <param name="code">null = the default language</param>
	public static string Of(Dictionary<string, string>? excerpts, string? code) =>
		Shorten(excerpts?.GetValueOrDefault(code ?? Default) ?? excerpts?.GetValueOrDefault(Default) ?? "");

	/// <summary>At most <see cref="MaxLength"/> characters including the "…", cut between words where there is a space.</summary>
	public static string Shorten(string text)
	{
		if (text.Length <= MaxLength)
			return text;
		var end = MaxLength - 1;
		// the last space may be the character right after the cut
		var space = text.LastIndexOf(' ', end);
		if (space > 0)
			end = space;
		// no half emoji
		else if (char.IsHighSurrogate(text[end - 1]))
			end--;
		return text[..end].TrimEnd() + "…";
	}

	/// <summary>Posts published before the column existed; call after every migration (start, restored backup).</summary>
	public static async Task FillMissingAsync(AppDbContext db, CancellationToken ct = default)
	{
		var missing = db.Pages.AsNoTracking()
			.Where(p => p.Kind == PageKind.Post && p.PublishedBlocks != null && p.PublishedExcerpts == null);
		// one tree at a time: up to 2 MB each
		foreach (var id in await missing.Select(p => p.Id).ToListAsync(ct))
		{
			var blocks = await db.Pages.Where(p => p.Id == id).Select(p => p.PublishedBlocks).SingleOrDefaultAsync(ct);
			if (blocks is null)
				continue;
			var excerpts = From(blocks);
			await db.Pages.Where(p => p.Id == id && p.PublishedExcerpts == null)
				.ExecuteUpdateAsync(set => set.SetProperty(p => p.PublishedExcerpts, excerpts), ct);
		}
	}
}
