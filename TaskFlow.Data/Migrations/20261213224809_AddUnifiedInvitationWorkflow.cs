using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUnifiedInvitationWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "WorkspaceInvitations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeclinedAt",
                table: "WorkspaceInvitations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InvitedProjectRole",
                table: "WorkspaceInvitations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InvitedTeamRole",
                table: "WorkspaceInvitations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvitedUserId",
                table: "WorkspaceInvitations",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResourceId",
                table: "WorkspaceInvitations",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<int>(
                name: "ResourceType",
                table: "WorkspaceInvitations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "WorkspaceInvitations",
                type: "datetime2",
                nullable: true);

            // Rows created before this migration are workspace invitations, so
            // derive both unified target columns from the existing WorkspaceId.
            migrationBuilder.Sql(
                "UPDATE WorkspaceInvitations SET ResourceType = 1 WHERE ResourceType = 0;");

            migrationBuilder.Sql(
                "UPDATE WorkspaceInvitations SET ResourceId = WorkspaceId WHERE ResourceId = '00000000-0000-0000-0000-000000000000';");

            migrationBuilder.CreateIndex(
                name: "IX_WorkspaceInvitations_InvitedUserId",
                table: "WorkspaceInvitations",
                column: "InvitedUserId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkspaceInvitations_ResourceType_ResourceId_InvitedUserId_Status",
                table: "WorkspaceInvitations",
                columns: new[] { "ResourceType", "ResourceId", "InvitedUserId", "Status" });

            migrationBuilder.AddForeignKey(
                name: "FK_WorkspaceInvitations_AspNetUsers_InvitedUserId",
                table: "WorkspaceInvitations",
                column: "InvitedUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkspaceInvitations_AspNetUsers_InvitedUserId",
                table: "WorkspaceInvitations");

            migrationBuilder.DropIndex(
                name: "IX_WorkspaceInvitations_InvitedUserId",
                table: "WorkspaceInvitations");

            migrationBuilder.DropIndex(
                name: "IX_WorkspaceInvitations_ResourceType_ResourceId_InvitedUserId_Status",
                table: "WorkspaceInvitations");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "WorkspaceInvitations");

            migrationBuilder.DropColumn(
                name: "DeclinedAt",
                table: "WorkspaceInvitations");

            migrationBuilder.DropColumn(
                name: "InvitedProjectRole",
                table: "WorkspaceInvitations");

            migrationBuilder.DropColumn(
                name: "InvitedTeamRole",
                table: "WorkspaceInvitations");

            migrationBuilder.DropColumn(
                name: "InvitedUserId",
                table: "WorkspaceInvitations");

            migrationBuilder.DropColumn(
                name: "ResourceId",
                table: "WorkspaceInvitations");

            migrationBuilder.DropColumn(
                name: "ResourceType",
                table: "WorkspaceInvitations");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "WorkspaceInvitations");
        }
    }
}
