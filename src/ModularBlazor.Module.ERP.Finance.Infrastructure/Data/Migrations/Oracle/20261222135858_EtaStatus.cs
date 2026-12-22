using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class EtaStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EtaDecidedAt",
                table: "erp_finance_sales_documents",
                type: "TIMESTAMP(7) WITH TIME ZONE",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaLongId",
                table: "erp_finance_sales_documents",
                type: "NVARCHAR2(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaReasons",
                table: "erp_finance_sales_documents",
                type: "NCLOB",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaShareUrl",
                table: "erp_finance_sales_documents",
                type: "NVARCHAR2(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaStatus",
                table: "erp_finance_sales_documents",
                type: "NVARCHAR2(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaUuid",
                table: "erp_finance_sales_documents",
                type: "NVARCHAR2(100)",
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
