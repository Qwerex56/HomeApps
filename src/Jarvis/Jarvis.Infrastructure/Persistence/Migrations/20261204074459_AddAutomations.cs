using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jarvis.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAutomations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ToolCalls_Runs_RunId",
                table: "ToolCalls");

            migrationBuilder.AlterColumn<Guid>(
                name: "RunId",
                table: "ToolCalls",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "AutomationId",
                table: "ToolCalls",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AutomationName",
                table: "ToolCalls",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HouseholdId",
                table: "ToolCalls",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Automations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uuid", nullable: true),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    ApprovalStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ApprovalReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    TriggerJson = table.Column<string>(type: "jsonb", nullable: false),
                    ConditionJson = table.Column<string>(type: "jsonb", nullable: true),
                    ActionsJson = table.Column<string>(type: "jsonb", nullable: false),
                    LastTriggerStateJson = table.Column<string>(type: "jsonb", nullable: true),
                    ConfirmedActionsHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ConsecutiveFailures = table.Column<int>(type: "integer", nullable: false),
                    DisabledByFailures = table.Column<bool>(type: "boolean", nullable: false),
                    LastRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Automations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AutomationRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AutomationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TriggerEventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Summary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AutomationRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AutomationRuns_Automations_AutomationId",
                        column: x => x.AutomationId,
                        principalTable: "Automations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ToolCalls_HouseholdId_CalledAt",
                table: "ToolCalls",
                columns: new[] { "HouseholdId", "CalledAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ToolCalls_UserId_CalledAt",
                table: "ToolCalls",
                columns: new[] { "UserId", "CalledAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AutomationRuns_AutomationId_TriggerEventId",
                table: "AutomationRuns",
                columns: new[] { "AutomationId", "TriggerEventId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AutomationRuns_StartedAt",
                table: "AutomationRuns",
                column: "StartedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Automations_AuthorUserId",
                table: "Automations",
                column: "AuthorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Automations_HouseholdId",
                table: "Automations",
                column: "HouseholdId");

            migrationBuilder.AddForeignKey(
                name: "FK_ToolCalls_Runs_RunId",
                table: "ToolCalls",
                column: "RunId",
                principalTable: "Runs",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ToolCalls_Runs_RunId",
                table: "ToolCalls");

            migrationBuilder.DropTable(
                name: "AutomationRuns");

            migrationBuilder.DropTable(
                name: "Automations");

            migrationBuilder.DropIndex(
                name: "IX_ToolCalls_HouseholdId_CalledAt",
                table: "ToolCalls");

            migrationBuilder.DropIndex(
                name: "IX_ToolCalls_UserId_CalledAt",
                table: "ToolCalls");

            migrationBuilder.DropColumn(
                name: "AutomationId",
                table: "ToolCalls");

            migrationBuilder.DropColumn(
                name: "AutomationName",
                table: "ToolCalls");

            migrationBuilder.DropColumn(
                name: "HouseholdId",
                table: "ToolCalls");

            migrationBuilder.AlterColumn<Guid>(
                name: "RunId",
                table: "ToolCalls",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ToolCalls_Runs_RunId",
                table: "ToolCalls",
                column: "RunId",
                principalTable: "Runs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
