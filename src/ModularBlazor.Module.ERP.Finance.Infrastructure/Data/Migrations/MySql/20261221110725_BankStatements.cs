using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class BankStatements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "erp_finance_bank_statements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    BankAccountCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    FileName = table.Column<string>(type: "varchar(260)", maxLength: 260, nullable: false),
                    FileHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ImportedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    ImportedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_bank_statements", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "bank_statement_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    LineNumber = table.Column<int>(type: "int", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    Reference = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    MatchedLineId = table.Column<int>(type: "int", nullable: true),
                    MatchedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    MatchedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PendingEntryId = table.Column<int>(type: "int", nullable: true),
                    BankStatementId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_statement_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bank_statement_lines_erp_finance_bank_statements_BankStateme~",
                        column: x => x.BankStatementId,
                        principalTable: "erp_finance_bank_statements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_bank_statement_lines_BankStatementId",
                table: "bank_statement_lines",
                column: "BankStatementId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_statement_lines_MatchedLineId",
                table: "bank_statement_lines",
                column: "MatchedLineId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_bank_statements_TenantId",
                table: "erp_finance_bank_statements",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_bank_statements_TenantId_CompanyCode_BankAccount~",
                table: "erp_finance_bank_statements",
                columns: new[] { "TenantId", "CompanyCode", "BankAccountCode", "FileHash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bank_statement_lines");

            migrationBuilder.DropTable(
                name: "erp_finance_bank_statements");
        }
    }
}
