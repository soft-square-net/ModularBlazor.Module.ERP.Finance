using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class BankRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "erp_finance_bank_rules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    BankAccountCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Contains = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    Direction = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    AccountCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_bank_rules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_bank_rules_TenantId",
                table: "erp_finance_bank_rules",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_bank_rules_TenantId_CompanyCode_BankAccountCode",
                table: "erp_finance_bank_rules",
                columns: new[] { "TenantId", "CompanyCode", "BankAccountCode" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "erp_finance_bank_rules");
        }
    }
}
