using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jarvis.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJarvisAutomationUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AutomationAccountDailyLimit",
                table: "JarvisLlmSettings",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<int>(
                name: "AutomationHouseholdDailyLimit",
                table: "JarvisLlmSettings",
                type: "integer",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "AutomationTimeoutSeconds",
                table: "JarvisLlmSettings",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<decimal>(
                name: "DailyBudgetUsd",
                table: "JarvisLlmSettings",
                type: "numeric(10,4)",
                precision: 10,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "JarvisAutomationUsages",
                columns: table => new
                {
                    Scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    DateUtc = table.Column<DateOnly>(type: "date", nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false),
                    EstimatedCostUsd = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JarvisAutomationUsages", x => new { x.Scope, x.ScopeId, x.DateUtc });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JarvisAutomationUsages");

            migrationBuilder.DropColumn(
                name: "AutomationAccountDailyLimit",
                table: "JarvisLlmSettings");

            migrationBuilder.DropColumn(
                name: "AutomationHouseholdDailyLimit",
                table: "JarvisLlmSettings");

            migrationBuilder.DropColumn(
                name: "AutomationTimeoutSeconds",
                table: "JarvisLlmSettings");

            migrationBuilder.DropColumn(
                name: "DailyBudgetUsd",
                table: "JarvisLlmSettings");
        }
    }
}
