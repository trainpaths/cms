using api_backend.Models.Dto;
using api_backend.Models.Pages;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Pages;

/// <summary>Tags of pages: created on first use, deleted with their last page.</summary>
public static class PageTagging
{
	/// <summary>Tags in use, most used first (autocomplete + "popular" suggestions).</summary>
	public static async Task<List<TagUsage>> ListAsync(AppDbContext db, CancellationToken ct) =>
		await db.Tags.AsNoTracking()
			.Where(t => t.PageTags.Any())
			.OrderByDescending(t => t.PageTags.Count).ThenBy(t => t.Name)
			.Select(t => new TagUsage(t.Name, t.PageTags.Count))
			.ToListAsync(ct);

	/// <summary>Normalized, deduplicated tag names, or the first validation error.</summary>
	public static (List<string> Names, string? Error) Normalize(List<string> raw)
	{
		var names = new List<string>();
		foreach (var value in raw)
		{
			var name = Tag.Normalize(value ?? "");
			if (name.Length is 0 or > TagLimits.MaxLength)
				return (names, $"Tags must be 1-{TagLimits.MaxLength} characters.");
			if (name.Any(char.IsWhiteSpace))
				return (names, $"Tags are single words: \"{name}\" contains a space.");
			if (!names.Contains(name))
				names.Add(name);
		}
		return names.Count > TagLimits.MaxPerPage
			? (names, $"A page may have at most {TagLimits.MaxPerPage} tags.")
			: (names, null);
	}

	// new tags are only tracked; the caller saves
	public static async Task<List<Tag>> LoadOrCreateAsync(AppDbContext db, List<string> names, CancellationToken ct)
	{
		var tags = await db.Tags.Where(t => names.Contains(t.Name)).ToListAsync(ct);
		foreach (var name in names.Where(n => tags.All(t => t.Name != n)))
		{
			var tag = new Tag { Name = name };
			db.Tags.Add(tag);
			tags.Add(tag);
		}
		return tags;
	}

	// autocomplete only offers tags that are still on some page
	public static Task DeleteUnusedAsync(AppDbContext db, CancellationToken ct) =>
		db.Tags.Where(t => !t.PageTags.Any()).ExecuteDeleteAsync(ct);
}
