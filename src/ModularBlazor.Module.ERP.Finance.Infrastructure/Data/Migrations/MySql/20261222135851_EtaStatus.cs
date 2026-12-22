using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class EtaStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EtaDecidedAt",
                table: "erp_finance_sales_documents",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaLongId",
                table: "erp_finance_sales_documents",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaReasons",
                table: "erp_finance_sales_documents",
                type: "varchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaShareUrl",
                table: "erp_finance_sales_documents",
                type: "varchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaStatus",
                table: "erp_finance_sales_documents",
                type: "varchar(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaUuid",
                table: "erp_finance_sales_documents",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EtaDecidedAt",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaLongId",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaReasons",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaShareUrl",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaStatus",
                table: "erp_finance_sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaUuid",
                table: "erp_finance_sales_documents");
        }
    }
}
