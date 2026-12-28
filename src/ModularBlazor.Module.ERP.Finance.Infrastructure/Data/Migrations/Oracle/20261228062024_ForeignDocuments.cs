using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ForeignDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ForeignNet",
                table: "sales_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTax",
                table: "sales_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTotal",
                table: "sales_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignUnitPrice",
                table: "sales_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignNet",
                table: "purchase_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTax",
                table: "purchase_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTotal",
                table: "purchase_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignUnitPrice",
                table: "purchase_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "erp_finance_sales_documents",
                type: "DECIMAL(19,6)",
                precision: 19,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForeignCurrency",
                table: "erp_finance_sales_documents",
                type: "NVARCHAR2(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignGrossTotal",
                table: "erp_finance_sales_documents",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignNetTotal",
                table: "erp_finance_sales_documents",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTaxTotal",
                table: "erp_finance_sales_documents",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "erp_finance_purchase_documents",
                type: "DECIMAL(19,6)",
                precision: 19,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForeignCurrency",
                table: "erp_finance_purchase_documents",
                type: "NVARCHAR2(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignGrossTotal",
                table: "erp_finance_purchase_documents",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignNetTotal",
                table: "erp_finance_purchase_documents",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTaxTotal",
                table: "erp_finance_purchase_documents",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ForeignNet",
                table: "sales_lines");

            migrationBuilder.DropColumn(
                name: "ForeignTax",
                table: "sales_lines");

            migrationBuilder.DropColumn(
                name: "ForeignTotal",
                table: "sales_lines");

            migrationBuilder.DropColumn(
                name: "ForeignUnitPrice",
                table: "sales_lines");

            migrationBuilder.DropColumn(
                name: "ForeignNet",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "ForeignTax",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "ForeignTotal",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "ForeignUnitPrice",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignCurrency",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignGrossTotal",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignNetTotal",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignTaxTotal",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "erp_finance_purchase_documents");

            migrationBuilder.DropColumn(
                name: "ForeignCurrency",
                table: "erp_finance_purchase_documents");

            migrationBuilder.DropColumn(
                name: "ForeignGrossTotal",
                table: "erp_finance_purchase_documents");

            migrationBuilder.DropColumn(
                name: "ForeignNetTotal",
                table: "erp_finance_purchase_documents");

            migrationBuilder.DropColumn(
                name: "ForeignTaxTotal",
                table: "erp_finance_purchase_documents");
        }
    }
}
