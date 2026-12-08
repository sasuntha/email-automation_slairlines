using System;
using EmailAutomation.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmailAutomation.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261208090000_AddFaqEmbeddings")]
    public partial class AddFaqEmbeddings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "LexicalScore",
                table: "FaqMatches",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScoringMethod",
                table: "FaqMatches",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "Lexical");

            migrationBuilder.AddColumn<decimal>(
                name: "ThresholdApplied",
                table: "FaqMatches",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FaqEmbeddings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    QuestionId = table.Column<long>(type: "bigint", nullable: false),
                    SourceText = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Dimensions = table.Column<int>(type: "int", nullable: false),
                    Vector = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FaqEmbeddings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FaqEmbeddings_FaqQuestions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "FaqQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FaqEmbeddings_QuestionId_Model",
                table: "FaqEmbeddings",
                columns: new[] { "QuestionId", "Model" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "FaqEmbeddings");
            migrationBuilder.DropColumn(name: "LexicalScore", table: "FaqMatches");
            migrationBuilder.DropColumn(name: "ScoringMethod", table: "FaqMatches");
            migrationBuilder.DropColumn(name: "ThresholdApplied", table: "FaqMatches");
        }
    }
}
