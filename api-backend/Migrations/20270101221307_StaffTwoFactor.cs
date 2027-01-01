using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api_backend.Migrations;

/// <inheritdoc />
public partial class StaffTwoFactor : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "CodesLockedUntil",
            table: "staff",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "FailedCodes",
            table: "staff",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "FailedPasswords",
            table: "staff",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PasswordLockedUntil",
            table: "staff",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "TotpConfirmedAt",
            table: "staff",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "TotpLastStep",
            table: "staff",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TotpPendingSecret",
            table: "staff",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TotpSecret",
            table: "staff",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "TwoFactorAt",
            table: "refresh_tokens",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "staff_recovery_codes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                StaffId = table.Column<Guid>(type: "uuid", nullable: false),
                CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_staff_recovery_codes", x => x.Id);
                table.ForeignKey(
                    name: "FK_staff_recovery_codes_staff_StaffId",
                    column: x => x.StaffId,
                    principalTable: "staff",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_staff_recovery_codes_StaffId",
            table: "staff_recovery_codes",
            column: "StaffId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "staff_recovery_codes");

        migrationBuilder.DropColumn(
            name: "CodesLockedUntil",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "FailedCodes",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "FailedPasswords",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "PasswordLockedUntil",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "TotpConfirmedAt",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "TotpLastStep",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "TotpPendingSecret",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "TotpSecret",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "TwoFactorAt",
            table: "refresh_tokens");
    }
}
