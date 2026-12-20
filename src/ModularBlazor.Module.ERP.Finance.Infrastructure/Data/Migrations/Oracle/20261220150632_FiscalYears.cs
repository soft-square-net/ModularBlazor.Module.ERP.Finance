using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class FiscalYears : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "erp_finance_fiscal_years",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Code = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    StartDate = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    EndDate = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_fiscal_years", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "erp_finance_number_counters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    FiscalYearId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    DocumentType = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                    Prefix = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    LastNumber = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_number_counters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_erp_finance_number_counters_erp_finance_fiscal_years_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "erp_finance_fiscal_years",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fiscal_periods",
                columns: table => new
                {
                    Number = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    FiscalYearId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    StartDate = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    EndDate = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    Status = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    ReopenReason = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fiscal_periods", x => new { x.FiscalYearId, x.Number });
                    table.ForeignKey(
                        name: "FK_fiscal_periods_erp_finance_fiscal_years_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "erp_finance_fiscal_years",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_fiscal_years_TenantId",
                table: "erp_finance_fiscal_years",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_fiscal_years_TenantId_CompanyCode_Code",
                table: "erp_finance_fiscal_years",
                columns: new[] { "TenantId", "CompanyCode", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_number_counters_FiscalYearId_DocumentType",
                table: "erp_finance_number_counters",
                columns: new[] { "FiscalYearId", "DocumentType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_number_counters_TenantId",
                table: "erp_finance_number_counters",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "erp_finance_number_counters");

            migrationBuilder.DropTable(
                name: "fiscal_periods");

            migrationBuilder.DropTable(
                name: "erp_finance_fiscal_years");
        }
    }
}
