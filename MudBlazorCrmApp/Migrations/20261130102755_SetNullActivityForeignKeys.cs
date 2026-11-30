using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MudBlazorCrmApp.Migrations
{
    /// <inheritdoc />
    public partial class SetNullActivityForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Activity_Contact_ContactId",
                table: "Activity");

            migrationBuilder.DropForeignKey(
                name: "FK_Activity_Customer_CustomerId",
                table: "Activity");

            migrationBuilder.DropForeignKey(
                name: "FK_Activity_Lead_LeadId",
                table: "Activity");

            migrationBuilder.DropForeignKey(
                name: "FK_Activity_Opportunity_OpportunityId",
                table: "Activity");

            migrationBuilder.AddForeignKey(
                name: "FK_Activity_Contact_ContactId",
                table: "Activity",
                column: "ContactId",
                principalTable: "Contact",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Activity_Customer_CustomerId",
                table: "Activity",
                column: "CustomerId",
                principalTable: "Customer",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Activity_Lead_LeadId",
                table: "Activity",
                column: "LeadId",
                principalTable: "Lead",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Activity_Opportunity_OpportunityId",
                table: "Activity",
                column: "OpportunityId",
                principalTable: "Opportunity",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Activity_Contact_ContactId",
                table: "Activity");

            migrationBuilder.DropForeignKey(
                name: "FK_Activity_Customer_CustomerId",
                table: "Activity");

            migrationBuilder.DropForeignKey(
                name: "FK_Activity_Lead_LeadId",
                table: "Activity");

            migrationBuilder.DropForeignKey(
                name: "FK_Activity_Opportunity_OpportunityId",
                table: "Activity");

            migrationBuilder.AddForeignKey(
                name: "FK_Activity_Contact_ContactId",
                table: "Activity",
                column: "ContactId",
                principalTable: "Contact",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Activity_Customer_CustomerId",
                table: "Activity",
                column: "CustomerId",
                principalTable: "Customer",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Activity_Lead_LeadId",
                table: "Activity",
                column: "LeadId",
                principalTable: "Lead",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Activity_Opportunity_OpportunityId",
                table: "Activity",
                column: "OpportunityId",
                principalTable: "Opportunity",
                principalColumn: "Id");
        }
    }
}
