using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Auth.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConnectedAppEventGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EventsAccount",
                table: "Sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "EventsHouseholdIds",
                table: "Sessions",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "EventsLocation",
                table: "Sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EventsRead",
                table: "Sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EventsWebhook",
                table: "Sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "EventsWebhookHost",
                table: "Sessions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "EventsAccount",
                table: "AuthorizationCodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "EventsHouseholdIds",
                table: "AuthorizationCodes",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "EventsLocation",
                table: "AuthorizationCodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EventsRead",
                table: "AuthorizationCodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EventsWebhook",
                table: "AuthorizationCodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "EventsWebhookHost",
                table: "AuthorizationCodes",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EventsAccount",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "EventsHouseholdIds",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "EventsLocation",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "EventsRead",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "EventsWebhook",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "EventsWebhookHost",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "EventsAccount",
                table: "AuthorizationCodes");

            migrationBuilder.DropColumn(
                name: "EventsHouseholdIds",
                table: "AuthorizationCodes");

            migrationBuilder.DropColumn(
                name: "EventsLocation",
                table: "AuthorizationCodes");

            migrationBuilder.DropColumn(
                name: "EventsRead",
                table: "AuthorizationCodes");

            migrationBuilder.DropColumn(
                name: "EventsWebhook",
                table: "AuthorizationCodes");

            migrationBuilder.DropColumn(
                name: "EventsWebhookHost",
                table: "AuthorizationCodes");
        }
    }
}
