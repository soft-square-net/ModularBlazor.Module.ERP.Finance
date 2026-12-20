using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class PostingRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CostCentre",
                schema: "erp_finance",
                table: "journal_lines",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "posting_requests",
                schema: "erp_finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SourceModule = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DocumentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DocumentId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DocumentVersion = table.Column<int>(type: "int", nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    EntryNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    RejectionCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Request = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_posting_requests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "posting_rules",
                schema: "erp_finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DocumentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Side = table.Column<int>(type: "int", nullable: false),
                    AccountCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_posting_rules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_posting_requests_TenantId",
                schema: "erp_finance",
                table: "posting_requests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_posting_requests_TenantId_CompanyCode_Status",
                schema: "erp_finance",
                table: "posting_requests",
                columns: new[] { "TenantId", "CompanyCode", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_posting_requests_TenantId_SourceModule_DocumentType_DocumentId",
                schema: "erp_finance",
                table: "posting_requests",
                columns: new[] { "TenantId", "SourceModule", "DocumentType", "DocumentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_posting_rules_TenantId",
                schema: "erp_finance",
                table: "posting_rules",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_posting_rules_TenantId_CompanyCode_DocumentType_Role",
                schema: "erp_finance",
                table: "posting_rules",
                columns: new[] { "TenantId", "CompanyCode", "DocumentType", "Role" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "posting_requests",
                schema: "erp_finance");

            migrationBuilder.DropTable(
                name: "posting_rules",
                schema: "erp_finance");

            migrationBuilder.DropColumn(
                name: "CostCentre",
                schema: "erp_finance",
                table: "journal_lines");
        }
    }
}
