using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <inheritdoc />
public partial class PostRichText : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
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

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PublishedRichText",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "RichText",
            table: "pages");
    }
}
