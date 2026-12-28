using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Migrations.MySql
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    JournalLineId = table.Column<int>(type: "int", nullable: false),
                    StatementLineId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_statement_line_matches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bank_statement_line_matches_bank_statement_lines_StatementLi~",
                        column: x => x.StatementLineId,
                        principalTable: "bank_statement_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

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
