using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class PostingRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CostCentre",
                table: "journal_lines",
                type: "NVARCHAR2(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "erp_finance_posting_requests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    SourceModule = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                    DocumentType = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                    DocumentId = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    DocumentVersion = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Date = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    Status = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    EntryNumber = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                    RejectionCode = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                    Reason = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    Request = table.Column<string>(type: "NVARCHAR2(2000)", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_posting_requests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "erp_finance_posting_rules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    DocumentType = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                    Role = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                    Side = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    AccountCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_posting_rules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_requests_TenantId",
                table: "erp_finance_posting_requests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_requests_TenantId_CompanyCode_Status",
                table: "erp_finance_posting_requests",
                columns: new[] { "TenantId", "CompanyCode", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_requests_TenantId_SourceModule_DocumentType_DocumentId",
                table: "erp_finance_posting_requests",
                columns: new[] { "TenantId", "SourceModule", "DocumentType", "DocumentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_rules_TenantId",
                table: "erp_finance_posting_rules",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_rules_TenantId_CompanyCode_DocumentType_Role",
                table: "erp_finance_posting_rules",
                columns: new[] { "TenantId", "CompanyCode", "DocumentType", "Role" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "erp_finance_posting_requests");

            migrationBuilder.DropTable(
                name: "erp_finance_posting_rules");

            migrationBuilder.DropColumn(
                name: "CostCentre",
                table: "journal_lines");
        }
    }
}
