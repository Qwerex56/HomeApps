using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jarvis.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAutomationGraphV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "TriggerJson",
                table: "Automations",
                type: "jsonb",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "jsonb");

            migrationBuilder.AlterColumn<string>(
                name: "ActionsJson",
                table: "Automations",
                type: "jsonb",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "AllowGuests",
                table: "Automations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowMembersToRun",
                table: "Automations",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "GraphJson",
                table: "Automations",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<int>(
                name: "GraphVersion",
                table: "Automations",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Automations",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Automation");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextRunAt",
                table: "Automations",
                type: "timestamp with time zone",
                nullable: true);

            // automations 2.4: every flow of the first version becomes trigger -> condition? -> then / else. The ids, columns and
            // rows are those of AutomationGraph.FromFlow. ConfirmedActionsHash is left as it is: it is the hash of the
            // actions as FlowActions, and AutomationGraph.Actions() gives the same list back, so a confirmation that
            // was valid stays valid and an unconfirmed (null) flow stays unconfirmed.
            migrationBuilder.Sql(@"
UPDATE ""Automations"" a SET ""GraphJson"" = jsonb_build_object(
  'version', 2,
  'nodes',
    jsonb_build_array(jsonb_build_object('id', 'trigger', 'type', 'trigger_event', 'position', jsonb_build_object('x', 80, 'y', 80), 'config', a.""TriggerJson""))
    || CASE WHEN a.""ConditionJson"" IS NULL THEN '[]'::jsonb
         ELSE jsonb_build_array(jsonb_build_object('id', 'condition', 'type', 'condition', 'position', jsonb_build_object('x', 360, 'y', 80), 'config', a.""ConditionJson"")) END
    || COALESCE((SELECT jsonb_agg(jsonb_build_object('id', 'then_' || t.ord, 'type', t.act->>'kind',
         'position', jsonb_build_object('x', 640, 'y', 80 + (t.ord - 1) * 120),
         'config', CASE t.act->>'kind' WHEN 'notify' THEN t.act->'notify' WHEN 'webhook' THEN t.act->'webhook'
                   ELSE CASE WHEN t.act->'args' IS NULL THEN jsonb_build_object('tool', t.act->'tool') ELSE jsonb_build_object('tool', t.act->'tool', 'args', t.act->'args') END END) ORDER BY t.ord)
       FROM jsonb_array_elements(a.""ActionsJson""->'then') WITH ORDINALITY AS t(act, ord)), '[]'::jsonb)
    || COALESCE((SELECT jsonb_agg(jsonb_build_object('id', 'else_' || t.ord, 'type', t.act->>'kind',
         'position', jsonb_build_object('x', 640, 'y', 80 + (t.ord - 1 + jsonb_array_length(COALESCE(a.""ActionsJson""->'then', '[]'::jsonb))) * 120),
         'config', CASE t.act->>'kind' WHEN 'notify' THEN t.act->'notify' WHEN 'webhook' THEN t.act->'webhook'
                   ELSE CASE WHEN t.act->'args' IS NULL THEN jsonb_build_object('tool', t.act->'tool') ELSE jsonb_build_object('tool', t.act->'tool', 'args', t.act->'args') END END) ORDER BY t.ord)
       FROM jsonb_array_elements(a.""ActionsJson""->'else') WITH ORDINALITY AS t(act, ord)), '[]'::jsonb),
  'edges',
    CASE WHEN a.""ConditionJson"" IS NULL THEN '[]'::jsonb
         ELSE jsonb_build_array(jsonb_build_object('id', 'e_condition', 'from', 'trigger', 'fromPort', 'out', 'to', 'condition')) END
    || COALESCE((SELECT jsonb_agg(jsonb_build_object('id', 'e_then_' || t.ord, 'from', CASE WHEN a.""ConditionJson"" IS NULL THEN 'trigger' ELSE 'condition' END,
         'fromPort', CASE WHEN a.""ConditionJson"" IS NULL THEN 'out' ELSE 'true' END, 'to', 'then_' || t.ord) ORDER BY t.ord)
       FROM jsonb_array_elements(a.""ActionsJson""->'then') WITH ORDINALITY AS t(act, ord)), '[]'::jsonb)
    || COALESCE((SELECT jsonb_agg(jsonb_build_object('id', 'e_else_' || t.ord, 'from', 'condition', 'fromPort', 'false', 'to', 'else_' || t.ord) ORDER BY t.ord)
       FROM jsonb_array_elements(a.""ActionsJson""->'else') WITH ORDINALITY AS t(act, ord)), '[]'::jsonb))
WHERE a.""GraphJson"" = '{}'::jsonb AND a.""TriggerJson"" IS NOT NULL;");
            migrationBuilder.Sql(@"ALTER TABLE ""Automations"" ALTER COLUMN ""GraphJson"" DROP DEFAULT;");

            migrationBuilder.AddColumn<string>(
                name: "OutputsJson",
                table: "AutomationRuns",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ParentRunId",
                table: "AutomationRuns",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StepsJson",
                table: "AutomationRuns",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TriggeredByUserId",
                table: "AutomationRuns",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TriggeredVia",
                table: "AutomationRuns",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Automations_NextRunAt",
                table: "Automations",
                column: "NextRunAt",
                filter: "\"Enabled\" = true AND \"NextRunAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AutomationRuns_ParentRunId",
                table: "AutomationRuns",
                column: "ParentRunId",
                filter: "\"ParentRunId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_AutomationRuns_AutomationRuns_ParentRunId",
                table: "AutomationRuns",
                column: "ParentRunId",
                principalTable: "AutomationRuns",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AutomationRuns_AutomationRuns_ParentRunId",
                table: "AutomationRuns");

            migrationBuilder.DropIndex(
                name: "IX_Automations_NextRunAt",
                table: "Automations");

            migrationBuilder.DropIndex(
                name: "IX_AutomationRuns_ParentRunId",
                table: "AutomationRuns");

            migrationBuilder.DropColumn(
                name: "AllowGuests",
                table: "Automations");

            migrationBuilder.DropColumn(
                name: "AllowMembersToRun",
                table: "Automations");

            migrationBuilder.DropColumn(
                name: "GraphJson",
                table: "Automations");

            migrationBuilder.DropColumn(
                name: "GraphVersion",
                table: "Automations");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Automations");

            migrationBuilder.DropColumn(
                name: "NextRunAt",
                table: "Automations");

            migrationBuilder.DropColumn(
                name: "OutputsJson",
                table: "AutomationRuns");

            migrationBuilder.DropColumn(
                name: "ParentRunId",
                table: "AutomationRuns");

            migrationBuilder.DropColumn(
                name: "StepsJson",
                table: "AutomationRuns");

            migrationBuilder.DropColumn(
                name: "TriggeredByUserId",
                table: "AutomationRuns");

            migrationBuilder.DropColumn(
                name: "TriggeredVia",
                table: "AutomationRuns");

            // graph-only automations have no trigger or actions: give them an empty object before NOT NULL.
            // (a '' literal is not valid jsonb, so EF's defaultValue "" fails in Postgres even on an empty table)
            migrationBuilder.Sql(@"UPDATE ""Automations"" SET ""TriggerJson"" = '{}'::jsonb WHERE ""TriggerJson"" IS NULL;");
            migrationBuilder.Sql(@"UPDATE ""Automations"" SET ""ActionsJson"" = '{}'::jsonb WHERE ""ActionsJson"" IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "TriggerJson",
                table: "Automations",
                type: "jsonb",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "jsonb",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ActionsJson",
                table: "Automations",
                type: "jsonb",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "jsonb",
                oldNullable: true);
        }
    }
}
