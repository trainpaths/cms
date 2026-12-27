using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <inheritdoc />
public partial class PostExcerpts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PublishedExcerpts",
            table: "pages",
            type: "jsonb",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PublishedExcerpts",
            table: "pages");
    }
}
