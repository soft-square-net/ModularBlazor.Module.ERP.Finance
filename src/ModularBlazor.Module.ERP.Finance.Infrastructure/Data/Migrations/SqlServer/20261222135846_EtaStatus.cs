using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class EtaStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EtaDecidedAt",
                schema: "erp_finance",
                table: "sales_documents",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaLongId",
                schema: "erp_finance",
                table: "sales_documents",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaReasons",
                schema: "erp_finance",
                table: "sales_documents",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaShareUrl",
                schema: "erp_finance",
                table: "sales_documents",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaStatus",
                schema: "erp_finance",
                table: "sales_documents",
                type: "nvarchar(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaUuid",
                schema: "erp_finance",
                table: "sales_documents",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EtaDecidedAt",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaLongId",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaReasons",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaShareUrl",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaStatus",
                schema: "erp_finance",
                table: "sales_documents");

            migrationBuilder.DropColumn(
                name: "EtaUuid",
                schema: "erp_finance",
                table: "sales_documents");
        }
    }
}
