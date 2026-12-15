using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <inheritdoc />
public partial class Posts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "HeroMediaId",
            table: "pages",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Kind",
            table: "pages",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Page");

        migrationBuilder.AddColumn<Guid>(
            name: "PublishedHeroMediaId",
            table: "pages",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_pages_Kind_Status_PublishedAt",
            table: "pages",
            columns: new[] { "Kind", "Status", "PublishedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_pages_Kind_Status_PublishedAt",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "HeroMediaId",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "Kind",
            table: "pages");

        migrationBuilder.DropColumn(
            name: "PublishedHeroMediaId",
            table: "pages");
    }
}
