using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class MultiMatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bank_statement_line_matches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    JournalLineId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    StatementLineId = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_statement_line_matches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bank_statement_line_matches_bank_statement_lines_StatementLineId",
                        column: x => x.StatementLineId,
                        principalTable: "bank_statement_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bank_statement_line_matches_JournalLineId",
                table: "bank_statement_line_matches",
                column: "JournalLineId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_statement_line_matches_StatementLineId",
                table: "bank_statement_line_matches",
                column: "StatementLineId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bank_statement_line_matches");
        }
    }
}
