using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class BankRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bank_rules",
                schema: "erp_finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BankAccountCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Contains = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Direction = table.Column<int>(type: "integer", nullable: false),
                    AccountCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_rules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bank_rules_TenantId",
                schema: "erp_finance",
                table: "bank_rules",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_rules_TenantId_CompanyCode_BankAccountCode",
                schema: "erp_finance",
                table: "bank_rules",
                columns: new[] { "TenantId", "CompanyCode", "BankAccountCode" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bank_rules",
                schema: "erp_finance");
        }
    }
}
