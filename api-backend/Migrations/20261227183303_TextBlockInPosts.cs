using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <summary>
/// A post's rich text becomes a Text block in front of its blocks, in the working copy and in the live snapshot (same
/// block id, so nothing turns into an unpublished change). Its translations and their source hashes move into the block.
/// </summary>
public partial class TextBlockInPosts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // pg_temp: gone with the connection
        migrationBuilder.Sql("""
            CREATE FUNCTION pg_temp.with_text_block(page uuid, blocks jsonb, doc jsonb, translations jsonb) RETURNS jsonb
            LANGUAGE sql AS $$
                SELECT CASE WHEN jsonb_typeof(doc) = 'object' OR t.texts IS NOT NULL
                    THEN jsonb_build_array(jsonb_strip_nulls(jsonb_build_object(
                        'id', 'text-' || replace(page::text, '-', ''),
                        'name', 'paragraph',
                        'attributes', jsonb_build_object('text', CASE WHEN jsonb_typeof(doc) = 'object' THEN doc ELSE '""' END),
                        'translations', t.texts,
                        'translationSources', t.sources,
                        'innerBlocks', '[]'::jsonb))) || blocks
                    ELSE blocks END
                FROM (
                    SELECT jsonb_object_agg(key, jsonb_build_object('text', value -> 'richText')) AS texts,
                        jsonb_object_agg(key, jsonb_build_object('text', value #> '{sources,richText}'))
                            FILTER (WHERE value #>> '{sources,richText}' <> '') AS sources
                    FROM jsonb_each(translations)
                    WHERE jsonb_typeof(value -> 'richText') = 'object'
                ) t
            $$;

            -- as the API stores them: no language without a text, no sources without a hash
            CREATE FUNCTION pg_temp.without_rich_text(translations jsonb) RETURNS jsonb
            LANGUAGE sql AS $$
                SELECT coalesce(jsonb_object_agg(key, value - 'richText' - 'sources' || CASE
                    WHEN concat(value #>> '{sources,title}', value #>> '{sources,metaTitle}', value #>> '{sources,metaDescription}') <> ''
                    THEN jsonb_build_object('sources', (value -> 'sources') - 'richText')
                    ELSE '{}' END), '{}')
                FROM jsonb_each(translations)
                WHERE concat(value ->> 'title', value ->> 'metaTitle', value ->> 'metaDescription') <> ''
            $$;

            UPDATE pages SET
                "Blocks" = pg_temp.with_text_block("Id", "Blocks", "RichText", "Translations"),
                "BlockCount" = "BlockCount" - jsonb_array_length("Blocks")
                    + jsonb_array_length(pg_temp.with_text_block("Id", "Blocks", "RichText", "Translations")),
                "PublishedBlocks" = pg_temp.with_text_block("Id", "PublishedBlocks", "PublishedRichText", "PublishedTranslations"),
                "Translations" = pg_temp.without_rich_text("Translations"),
                "PublishedTranslations" = pg_temp.without_rich_text("PublishedTranslations")
            WHERE jsonb_typeof("RichText") = 'object' OR jsonb_typeof("PublishedRichText") = 'object'
                OR jsonb_path_exists("Translations", '$.*.richText') OR jsonb_path_exists("PublishedTranslations", '$.*.richText');
            """);

        migrationBuilder.DropColumn(
            name: "PublishedRichText",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "RichText",
            table: "pages");
    }

    /// <summary>The columns only: the texts stay blocks.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PublishedRichText",
            table: "pages",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "RichText",
            table: "pages",
            type: "jsonb",
            nullable: true);
    }
}
