using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.MySql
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
                type: "varchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "erp_finance_posting_requests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    SourceModule = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    DocumentType = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    DocumentId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    DocumentVersion = table.Column<int>(type: "int", nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    EntryNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    RejectionCode = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    Request = table.Column<string>(type: "longtext", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_posting_requests", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "erp_finance_posting_rules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    DocumentType = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Role = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Side = table.Column<int>(type: "int", nullable: false),
                    AccountCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_posting_rules", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_requests_TenantId",
                table: "erp_finance_posting_requests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_requests_TenantId_CompanyCode_Status",
                table: "erp_finance_posting_requests",
                columns: new[] { "TenantId", "CompanyCode", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_requests_TenantId_SourceModule_DocumentT~",
                table: "erp_finance_posting_requests",
                columns: new[] { "TenantId", "SourceModule", "DocumentType", "DocumentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_rules_TenantId",
                table: "erp_finance_posting_rules",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_posting_rules_TenantId_CompanyCode_DocumentType_~",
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
