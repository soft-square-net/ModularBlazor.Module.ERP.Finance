using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class BankStatements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bank_statements",
                schema: "erp_finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BankAccountCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    FileHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ImportedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ImportedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_statements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bank_statement_lines",
                schema: "erp_finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LineNumber = table.Column<int>(type: "int", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    MatchedLineId = table.Column<int>(type: "int", nullable: true),
                    MatchedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    MatchedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PendingEntryId = table.Column<int>(type: "int", nullable: true),
                    BankStatementId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_statement_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bank_statement_lines_bank_statements_BankStatementId",
                        column: x => x.BankStatementId,
                        principalSchema: "erp_finance",
                        principalTable: "bank_statements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bank_statement_lines_BankStatementId",
                schema: "erp_finance",
                table: "bank_statement_lines",
                column: "BankStatementId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_statement_lines_MatchedLineId",
                schema: "erp_finance",
                table: "bank_statement_lines",
                column: "MatchedLineId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_statements_TenantId",
                schema: "erp_finance",
                table: "bank_statements",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_statements_TenantId_CompanyCode_BankAccountCode_FileHash",
                schema: "erp_finance",
                table: "bank_statements",
                columns: new[] { "TenantId", "CompanyCode", "BankAccountCode", "FileHash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bank_statement_lines",
                schema: "erp_finance");

            migrationBuilder.DropTable(
                name: "bank_statements",
                schema: "erp_finance");
        }
    }
}
