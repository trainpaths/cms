using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <inheritdoc />
public partial class Newsletter : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "newsletter_emails",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Position = table.Column<int>(type: "integer", nullable: false),
                Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Body = table.Column<string>(type: "jsonb", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_newsletter_emails", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "newsletter_settings",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                IntervalDays = table.Column<double>(type: "double precision", nullable: false),
                PostEmails = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_newsletter_settings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "newsletter_subscribers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                Token = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Lang = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ConfirmSentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Received = table.Column<Guid[]>(type: "uuid[]", nullable: false, defaultValueSql: "'{}'"),
                PendingPosts = table.Column<Guid[]>(type: "uuid[]", nullable: false, defaultValueSql: "'{}'"),
                LastSeriesAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastSentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                RejectedSince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_newsletter_subscribers", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_newsletter_subscribers_CreatedAt",
            table: "newsletter_subscribers",
            column: "CreatedAt");

        migrationBuilder.CreateIndex(
            name: "IX_newsletter_subscribers_DueAt",
            table: "newsletter_subscribers",
            column: "DueAt");

        migrationBuilder.CreateIndex(
            name: "IX_newsletter_subscribers_Email",
            table: "newsletter_subscribers",
            column: "Email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_newsletter_subscribers_Token",
            table: "newsletter_subscribers",
            column: "Token",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "newsletter_emails");

        migrationBuilder.DropTable(
            name: "newsletter_settings");

        migrationBuilder.DropTable(
            name: "newsletter_subscribers");
    }
}
