using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jarvis.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScopedLlmSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FallbackNote",
                table: "Runs",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModelSource",
                table: "Runs",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AllowScopedModels",
                table: "JarvisLlmSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "FallbackNote",
                table: "ConversationMessages",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Model",
                table: "ConversationMessages",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AccountLlmSettings",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    BaseUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApiKeyProtected = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    TimeoutSeconds = table.Column<int>(type: "integer", nullable: false, defaultValue: 10),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountLlmSettings", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "HouseholdLlmSettings",
                columns: table => new
                {
                    HouseholdId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OnlyHouseholdOrServer = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    BaseUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApiKeyProtected = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    TimeoutSeconds = table.Column<int>(type: "integer", nullable: false, defaultValue: 10),
                    DesktopUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConsentStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ConsentRequestedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ConsentRequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConsentDecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HouseholdLlmSettings", x => x.HouseholdId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HouseholdLlmSettings_DesktopUserId",
                table: "HouseholdLlmSettings",
                column: "DesktopUserId",
                filter: "\"DesktopUserId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountLlmSettings");

            migrationBuilder.DropTable(
                name: "HouseholdLlmSettings");

            migrationBuilder.DropColumn(
                name: "FallbackNote",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "ModelSource",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "AllowScopedModels",
                table: "JarvisLlmSettings");

            migrationBuilder.DropColumn(
                name: "FallbackNote",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "Model",
                table: "ConversationMessages");
        }
    }
}
