using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class StatementSignOff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ReopenedAt",
                table: "erp_finance_bank_statements",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReopenedBy",
                table: "erp_finance_bank_statements",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReopenedReason",
                table: "erp_finance_bank_statements",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SignedAt",
                table: "erp_finance_bank_statements",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignedBy",
                table: "erp_finance_bank_statements",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SignedDifference",
                table: "erp_finance_bank_statements",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignedNote",
                table: "erp_finance_bank_statements",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReopenedAt",
                table: "erp_finance_bank_statements");

            migrationBuilder.DropColumn(
                name: "ReopenedBy",
                table: "erp_finance_bank_statements");

            migrationBuilder.DropColumn(
                name: "ReopenedReason",
                table: "erp_finance_bank_statements");

            migrationBuilder.DropColumn(
                name: "SignedAt",
                table: "erp_finance_bank_statements");

            migrationBuilder.DropColumn(
                name: "SignedBy",
                table: "erp_finance_bank_statements");

            migrationBuilder.DropColumn(
                name: "SignedDifference",
                table: "erp_finance_bank_statements");

            migrationBuilder.DropColumn(
                name: "SignedNote",
                table: "erp_finance_bank_statements");
        }
    }
}
