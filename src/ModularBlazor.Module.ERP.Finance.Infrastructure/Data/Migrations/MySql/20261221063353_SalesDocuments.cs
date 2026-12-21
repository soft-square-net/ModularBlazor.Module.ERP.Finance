using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class SalesDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PartyCode",
                table: "journal_lines",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceId",
                table: "erp_finance_journal_entries",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                table: "erp_finance_journal_entries",
                type: "varchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Control",
                table: "erp_finance_accounts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "erp_finance_sales_documents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Currency = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false),
                    Number = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    PartyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    PartyNameEn = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    PartyNameAr = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    PartyTaxNumber = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PaymentTermCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true),
                    Reference = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    OriginalId = table.Column<int>(type: "int", nullable: true),
                    OriginalNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    NetTotal = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    TaxTotal = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    GrossTotal = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    EntryNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    CreatedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    ApprovedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PostedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    PostedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_sales_documents", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "sales_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    LineNumber = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    DiscountPercent = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                    TaxCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true),
                    TaxRate = table.Column<decimal>(type: "decimal(7,4)", precision: 7, scale: 4, nullable: false),
                    RevenueAccount = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Net = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Tax = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    SalesDocumentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_sales_lines_erp_finance_sales_documents_SalesDocumentId",
                        column: x => x.SalesDocumentId,
                        principalTable: "erp_finance_sales_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_PartyCode",
                table: "journal_lines",
                column: "PartyCode");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_sales_documents_TenantId",
                table: "erp_finance_sales_documents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_sales_documents_TenantId_CompanyCode_Date",
                table: "erp_finance_sales_documents",
                columns: new[] { "TenantId", "CompanyCode", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_sales_documents_TenantId_CompanyCode_Number",
                table: "erp_finance_sales_documents",
                columns: new[] { "TenantId", "CompanyCode", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_sales_documents_TenantId_CompanyCode_OriginalId",
                table: "erp_finance_sales_documents",
                columns: new[] { "TenantId", "CompanyCode", "OriginalId" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_sales_documents_TenantId_CompanyCode_PartyCode",
                table: "erp_finance_sales_documents",
                columns: new[] { "TenantId", "CompanyCode", "PartyCode" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_lines_SalesDocumentId",
                table: "sales_lines",
                column: "SalesDocumentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sales_lines");

            migrationBuilder.DropTable(
                name: "erp_finance_sales_documents");

            migrationBuilder.DropIndex(
                name: "IX_journal_lines_PartyCode",
                table: "journal_lines");

            migrationBuilder.DropColumn(
                name: "PartyCode",
                table: "journal_lines");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "erp_finance_journal_entries");

            migrationBuilder.DropColumn(
                name: "SourceType",
                table: "erp_finance_journal_entries");

            migrationBuilder.DropColumn(
                name: "Control",
                table: "erp_finance_accounts");
        }
    }
}
