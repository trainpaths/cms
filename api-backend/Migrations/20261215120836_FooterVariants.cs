using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <inheritdoc />
public partial class FooterVariants : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "FooterValues",
            table: "pages",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'{}'::jsonb");

        migrationBuilder.AddColumn<string>(
            name: "FooterVariant",
            table: "pages",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "PublishedFooterValues",
            table: "pages",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'{}'::jsonb");

        migrationBuilder.AddColumn<string>(
            name: "PublishedFooterVariant",
            table: "pages",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "FooterValues",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "FooterVariant",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "PublishedFooterValues",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "PublishedFooterVariant",
            table: "pages");
    }
}
