using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class SalesDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PartyCode",
                schema: "erp_finance",
                table: "journal_lines",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceId",
                schema: "erp_finance",
                table: "journal_entries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                schema: "erp_finance",
                table: "journal_entries",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Control",
                schema: "erp_finance",
                table: "accounts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "sales_documents",
                schema: "erp_finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PartyCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PartyNameEn = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PartyNameAr = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PartyTaxNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PaymentTermCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    OriginalId = table.Column<int>(type: "integer", nullable: true),
                    OriginalNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    NetTotal = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    TaxTotal = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    GrossTotal = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    EntryNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PostedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PostedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_documents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sales_lines",
                schema: "erp_finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    DiscountPercent = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: false),
                    TaxCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TaxRate = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    RevenueAccount = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Net = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    Tax = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    SalesDocumentId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_sales_lines_sales_documents_SalesDocumentId",
                        column: x => x.SalesDocumentId,
                        principalSchema: "erp_finance",
                        principalTable: "sales_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_PartyCode",
                schema: "erp_finance",
                table: "journal_lines",
                column: "PartyCode");

            migrationBuilder.CreateIndex(
                name: "IX_sales_documents_TenantId",
                schema: "erp_finance",
                table: "sales_documents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_documents_TenantId_CompanyCode_Date",
                schema: "erp_finance",
                table: "sales_documents",
                columns: new[] { "TenantId", "CompanyCode", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_documents_TenantId_CompanyCode_Number",
                schema: "erp_finance",
                table: "sales_documents",
                columns: new[] { "TenantId", "CompanyCode", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_documents_TenantId_CompanyCode_OriginalId",
                schema: "erp_finance",
                table: "sales_documents",
                columns: new[] { "TenantId", "CompanyCode", "OriginalId" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_documents_TenantId_CompanyCode_PartyCode",
                schema: "erp_finance",
                table: "sales_documents",
                columns: new[] { "TenantId", "CompanyCode", "PartyCode" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_lines_SalesDocumentId",
                schema: "erp_finance",
                table: "sales_lines",
                column: "SalesDocumentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sales_lines",
                schema: "erp_finance");

            migrationBuilder.DropTable(
                name: "sales_documents",
                schema: "erp_finance");

            migrationBuilder.DropIndex(
                name: "IX_journal_lines_PartyCode",
                schema: "erp_finance",
                table: "journal_lines");

            migrationBuilder.DropColumn(
                name: "PartyCode",
                schema: "erp_finance",
                table: "journal_lines");

            migrationBuilder.DropColumn(
                name: "SourceId",
                schema: "erp_finance",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "SourceType",
                schema: "erp_finance",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "Control",
                schema: "erp_finance",
                table: "accounts");
        }
    }
}
