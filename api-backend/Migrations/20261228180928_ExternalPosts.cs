using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <inheritdoc />
public partial class _20261228180928_ExternalPosts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ExternalUrl",
            table: "pages",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PublishedExternalUrl",
            table: "pages",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ExternalUrl",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "PublishedExternalUrl",
            table: "pages");
    }
}
