using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class ForeignDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ForeignNet",
                schema: "erp_finance",
                table: "sales_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTax",
                schema: "erp_finance",
                table: "sales_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTotal",
                schema: "erp_finance",
                table: "sales_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignUnitPrice",
                schema: "erp_finance",
                table: "sales_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                schema: "erp_finance",
                table: "sales_documents",
                type: "numeric(19,6)",
                precision: 19,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForeignCurrency",
                schema: "erp_finance",
                table: "sales_documents",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignGrossTotal",
                schema: "erp_finance",
                table: "sales_documents",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignNetTotal",
                schema: "erp_finance",
                table: "sales_documents",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTaxTotal",
                schema: "erp_finance",
                table: "sales_documents",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignNet",
                schema: "erp_finance",
                table: "purchase_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTax",
                schema: "erp_finance",
                table: "purchase_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTotal",
                schema: "erp_finance",
                table: "purchase_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignUnitPrice",
                schema: "erp_finance",
                table: "purchase_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                schema: "erp_finance",
                table: "purchase_documents",
                type: "numeric(19,6)",
                precision: 19,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForeignCurrency",
                schema: "erp_finance",
                table: "purchase_documents",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignGrossTotal",
                schema: "erp_finance",
                table: "purchase_documents",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignNetTotal",
                schema: "erp_finance",
                table: "purchase_documents",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ForeignTaxTotal",
                schema: "erp_finance",
                table: "purchase_documents",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ForeignNet",
                schema: "erp_finance",
                table: "sales_lines");

            migrationBuilder.DropColumn(
                name: "ForeignTax",
                schema: "erp_finance",
                table: "sales_lines");

            migrationBuilder.DropColumn(
                name: "ForeignTotal",
                schema: "erp_finance",
                table: "sales_lines");

            migrationBuilder.DropColumn(
                name: "ForeignUnitPrice",
                schema: "erp_finance",
                table: "sales_lines");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignCurrency",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignGrossTotal",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignNetTotal",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignTaxTotal",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "ForeignNet",
                schema: "erp_finance",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "ForeignTax",
                schema: "erp_finance",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "ForeignTotal",
                schema: "erp_finance",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "ForeignUnitPrice",
                schema: "erp_finance",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                schema: "erp_finance",
                table: "purchase_documents");

            migrationBuilder.DropColumn(
                name: "ForeignCurrency",
                schema: "erp_finance",
                table: "purchase_documents");

            migrationBuilder.DropColumn(
                name: "ForeignGrossTotal",
                schema: "erp_finance",
                table: "purchase_documents");

            migrationBuilder.DropColumn(
                name: "ForeignNetTotal",
                schema: "erp_finance",
                table: "purchase_documents");

            migrationBuilder.DropColumn(
                name: "ForeignTaxTotal",
                schema: "erp_finance",
                table: "purchase_documents");
        }
    }
}
