using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class MultiMatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bank_statement_line_matches",
                schema: "erp_finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    JournalLineId = table.Column<int>(type: "integer", nullable: false),
                    StatementLineId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_statement_line_matches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bank_statement_line_matches_bank_statement_lines_StatementL~",
                        column: x => x.StatementLineId,
                        principalSchema: "erp_finance",
                        principalTable: "bank_statement_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bank_statement_line_matches_JournalLineId",
                schema: "erp_finance",
                table: "bank_statement_line_matches",
                column: "JournalLineId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_statement_line_matches_StatementLineId",
                schema: "erp_finance",
                table: "bank_statement_line_matches",
                column: "StatementLineId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bank_statement_line_matches",
                schema: "erp_finance");
        }
    }
}
