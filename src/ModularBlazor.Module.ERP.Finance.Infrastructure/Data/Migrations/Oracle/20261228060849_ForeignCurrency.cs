using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ForeignCurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ForeignAmount",
                table: "journal_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForeignCurrency",
                table: "journal_lines",
                type: "NVARCHAR2(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Rate",
                table: "journal_lines",
                type: "DECIMAL(19,6)",
                precision: 19,
                scale: 6,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "erp_finance_currencies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Code = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                    NameEn = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    NameAr = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Decimals = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    IsActive = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    SourceVersion = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_currencies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "erp_finance_exchange_rates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    From = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                    To = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                    Date = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    Rate = table.Column<decimal>(type: "DECIMAL(19,6)", precision: 19, scale: 6, nullable: false),
                    Removed = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    SourceVersion = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_finance_exchange_rates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_currencies_TenantId",
                table: "erp_finance_currencies",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_currencies_TenantId_Code",
                table: "erp_finance_currencies",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_exchange_rates_TenantId",
                table: "erp_finance_exchange_rates",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_finance_exchange_rates_TenantId_From_To_Date",
                table: "erp_finance_exchange_rates",
                columns: new[] { "TenantId", "From", "To", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "erp_finance_currencies");

            migrationBuilder.DropTable(
                name: "erp_finance_exchange_rates");

            migrationBuilder.DropColumn(
                name: "ForeignAmount",
                table: "journal_lines");

            migrationBuilder.DropColumn(
                name: "ForeignCurrency",
                table: "journal_lines");

            migrationBuilder.DropColumn(
                name: "Rate",
                table: "journal_lines");
        }
    }
}
