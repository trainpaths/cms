using System.Text.Json;
using api_backend.Models.Auth;
using api_backend.Models.Dto;
using api_backend.Models.Pages;
using api_backend.Services.Cms;
using api_backend.Services.Pages;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace api_backend.Tests.Integration;

/// <summary>
/// The migration that moves a post's rich text (a column until then) into a Text block: from a database at the schema
/// before it, also what restoring an older backup runs.
/// </summary>
public class TextBlockMigrationTests : IAsyncLifetime
{
	private const string Before = "20261227113927_Newsletter";
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:19-alpine").Build();

	public async ValueTask InitializeAsync() => await _postgres.StartAsync();
	public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

	private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_postgres.GetConnectionString()).Options);

	private static string Doc(string text) =>
		$$"""{"type":"doc","content":[{"type":"paragraph","content":[{"text":"{{text}}","type":"text","marks":[{"type":"bold"}]}]}]}""";

	private const string OldBlocks = """[{"id":"b","name":"heading","attributes":{"text":"Below"},"innerBlocks":[]}]""";

	private static async Task<Guid> InsertAsync(AppDbContext db, string slug, string? richText, string? publishedRichText,
		string translations = "{}", string? publishedTranslations = null, bool published = true, bool changed = false)
	{
		var id = Guid.NewGuid();
		await db.Database.ExecuteSqlRawAsync("""
			INSERT INTO pages ("Id", "Title", "Slug", "Status", "Kind", "Blocks", "BlockCount", "RichText", "Translations", "PublishedTitle",
				"PublishedBlocks", "PublishedRichText", "PublishedTranslations", "HasUnpublishedChanges", "CreatedAt", "UpdatedAt", "PublishedAt")
			VALUES ({0}, 'Post', {1}, {2}, 'Post', {3}::jsonb, 1, {4}::jsonb, {5}::jsonb, {6}, {7}::jsonb, {8}::jsonb, {9}::jsonb, {10}, now(), now(), now())
			""",
			[
				id, slug, published ? "Published" : "Draft", OldBlocks, richText!, translations, published ? "Post" : null!,
				published ? OldBlocks : null!, publishedRichText!, publishedTranslations ?? translations, changed,
			], Ct);
		return id;
	}

	[Fact]
	public async Task RichTextBecomesTheFirstBlock_WithItsTranslations_AndNothingLooksUnpublished()
	{
		const string noText = "\"title\":\"\",\"metaTitle\":\"\",\"metaDescription\":\"\"";
		var translations = $$"""
			{"de":{"title":"Beitrag","metaTitle":"","metaDescription":"","richText":{{Doc("Hallo")}},
				"sources":{"title":"11111111","metaTitle":"","metaDescription":"","richText":"22222222"} },
			"fr":{{{noText}},"richText":{{Doc("Salut")}},"sources":{{{noText}},"richText":"33333333"} },
			"it":{"title":"Articolo","metaTitle":"","metaDescription":""} }
			""";
		Guid same, edited, onlyGerman, draft, plain;
		await using (var db = Db())
		{
			await db.GetService<IMigrator>().MigrateAsync(Before, Ct);
			same = await InsertAsync(db, "same", Doc("Hello"), Doc("Hello"), translations);
			edited = await InsertAsync(db, "edited", Doc("New"), Doc("Old"), changed: true);
			onlyGerman = await InsertAsync(db, "only-german", null, null,
				$$"""{"de":{{{noText}},"richText":{{Doc("Nur Deutsch")}} } }""");
			draft = await InsertAsync(db, "draft", Doc("Draft"), null, published: false);
			plain = await InsertAsync(db, "plain", null, null, """{"de":{"title":"Titel","metaTitle":"","metaDescription":""}}""");

			await db.Database.MigrateAsync(Ct);
		}

		await using var after = Db();
		var pages = await after.Pages.AsNoTracking().ToDictionaryAsync(p => p.Id, Ct);
		static string Text(Block block) => RichText.FirstParagraph(block.Attributes["text"]);

		var page = pages[same];
		page.BlockCount.Should().Be(2);
		page.Blocks.Select(b => b.Name).Should().Equal("paragraph", "heading");
		var text = page.Blocks[0];
		Text(text).Should().Be("Hello");
		text.Id.Should().Be(page.PublishedBlocks![0].Id).And.HaveLength(37);
		RichText.FirstParagraph(text.Translations!["de"]["text"]).Should().Be("Hallo");
		RichText.FirstParagraph(text.Translations["fr"]["text"]).Should().Be("Salut");
		text.Translations.Should().NotContainKey("it");
		text.TranslationSources!["de"]["text"].Should().Be("22222222");
		text.TranslationSources["fr"]["text"].Should().Be("33333333");
		page.Translations.Keys.Should().BeEquivalentTo("de", "it"); // French had the text only
		page.Translations["de"].Should().Be(new PageTextTranslation("Beitrag", Sources: new PageTextSources("11111111")));
		page.Translations["it"].Should().Be(new PageTextTranslation("Articolo"));

		Text(pages[edited].Blocks[0]).Should().Be("New");
		Text(pages[edited].PublishedBlocks![0]).Should().Be("Old");

		pages[onlyGerman].Blocks[0].Attributes["text"].GetString().Should().Be("");
		RichText.FirstParagraph(pages[onlyGerman].Blocks[0].Translations!["de"]["text"]).Should().Be("Nur Deutsch");
		pages[onlyGerman].Translations.Should().BeEmpty();

		Text(pages[draft].Blocks[0]).Should().Be("Draft");
		pages[draft].PublishedBlocks.Should().BeNull();

		pages[plain].Blocks.Should().ContainSingle();
		pages[plain].BlockCount.Should().Be(1);
		pages[plain].Translations["de"].Title.Should().Be("Titel");

		// the first save in the new version sends the same content back
		var staff = new Staff { Email = "a@b.c", PasswordHash = "x" };
		after.Staff.Add(staff);
		await after.SaveChangesAsync(Ct);
		foreach (var (id, changed) in new[] { (same, false), (edited, true), (onlyGerman, false), (plain, false) })
		{
			var sent = JsonSerializer.Deserialize<List<Block>>(JsonSerializer.Serialize(pages[id].Blocks, JsonSerializerOptions.Web),
				JsonSerializerOptions.Web);
			var saved = await new PageService(after, CmsConfig.Default).UpdateAsync(id,
				new UpdatePageRequest(null, null, sent, Translations: pages[id].Translations), staff.Id, Ct);
			saved.Value!.Page.HasUnpublishedChanges.Should().Be(changed, pages[id].Slug);
		}
	}
}
