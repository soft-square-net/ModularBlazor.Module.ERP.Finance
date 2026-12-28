using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class StatementSignOff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReopenedAt",
                schema: "erp_finance",
                table: "bank_statements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReopenedBy",
                schema: "erp_finance",
                table: "bank_statements",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReopenedReason",
                schema: "erp_finance",
                table: "bank_statements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SignedAt",
                schema: "erp_finance",
                table: "bank_statements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignedBy",
                schema: "erp_finance",
                table: "bank_statements",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SignedDifference",
                schema: "erp_finance",
                table: "bank_statements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignedNote",
                schema: "erp_finance",
                table: "bank_statements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReopenedAt",
                schema: "erp_finance",
                table: "bank_statements");

            migrationBuilder.DropColumn(
                name: "ReopenedBy",
                schema: "erp_finance",
                table: "bank_statements");

            migrationBuilder.DropColumn(
                name: "ReopenedReason",
                schema: "erp_finance",
                table: "bank_statements");

            migrationBuilder.DropColumn(
                name: "SignedAt",
                schema: "erp_finance",
                table: "bank_statements");

            migrationBuilder.DropColumn(
                name: "SignedBy",
                schema: "erp_finance",
                table: "bank_statements");

            migrationBuilder.DropColumn(
                name: "SignedDifference",
                schema: "erp_finance",
                table: "bank_statements");

            migrationBuilder.DropColumn(
                name: "SignedNote",
                schema: "erp_finance",
                table: "bank_statements");
        }
    }
}
