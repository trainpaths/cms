using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <inheritdoc />
public partial class MediaVariants : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Height",
            table: "media_assets",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int[]>(
            name: "VariantWidths",
            table: "media_assets",
            type: "integer[]",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.AddColumn<int>(
            name: "VariantsVersion",
            table: "media_assets",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "Width",
            table: "media_assets",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Height",
            table: "media_assets");

        migrationBuilder.DropColumn(
            name: "VariantWidths",
            table: "media_assets");

        migrationBuilder.DropColumn(
            name: "VariantsVersion",
            table: "media_assets");

        migrationBuilder.DropColumn(
            name: "Width",
            table: "media_assets");
    }
}
