using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class Treasury : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "erp_finance_bank_accounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Code = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    NameEn = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    NameAr = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    AccountCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    AccountNumber = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_bank_accounts", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "erp_finance_treasury_documents",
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
                    BankAccountCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    PartyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    PartyNameEn = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    PartyNameAr = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    PartyTaxNumber = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    WithholdingCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true),
                    WithholdingRate = table.Column<decimal>(type: "decimal(7,4)", precision: 7, scale: 4, nullable: false),
                    WithholdingBase = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    WithholdingAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Reference = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_erp_finance_treasury_documents", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "treasury_allocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    DocumentId = table.Column<int>(type: "int", nullable: false),
                    DocumentNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    TreasuryDocumentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_treasury_allocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_treasury_allocations_erp_finance_treasury_documents_Treasury~",
                        column: x => x.TreasuryDocumentId,
                        principalTable: "erp_finance_treasury_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_bank_accounts_TenantId",
                table: "erp_finance_bank_accounts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_bank_accounts_TenantId_CompanyCode_AccountCode",
                table: "erp_finance_bank_accounts",
                columns: new[] { "TenantId", "CompanyCode", "AccountCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_bank_accounts_TenantId_CompanyCode_Code",
                table: "erp_finance_bank_accounts",
                columns: new[] { "TenantId", "CompanyCode", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_treasury_documents_TenantId",
                table: "erp_finance_treasury_documents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_treasury_documents_TenantId_CompanyCode_Date",
                table: "erp_finance_treasury_documents",
                columns: new[] { "TenantId", "CompanyCode", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_treasury_documents_TenantId_CompanyCode_Number",
                table: "erp_finance_treasury_documents",
                columns: new[] { "TenantId", "CompanyCode", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_treasury_documents_TenantId_CompanyCode_PartyCode",
                table: "erp_finance_treasury_documents",
                columns: new[] { "TenantId", "CompanyCode", "PartyCode" });

            migrationBuilder.CreateIndex(
                name: "IX_treasury_allocations_DocumentId",
                table: "treasury_allocations",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_treasury_allocations_TreasuryDocumentId",
                table: "treasury_allocations",
                column: "TreasuryDocumentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "erp_finance_bank_accounts");

            migrationBuilder.DropTable(
                name: "treasury_allocations");

            migrationBuilder.DropTable(
                name: "erp_finance_treasury_documents");
        }
    }
}
