using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmailAutomation.Data.Migrations
{
    /// <inheritdoc />
    public partial class AllowEmbedAiOperation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (ActiveProvider == "Microsoft.EntityFrameworkCore.SqlServer")
            {
                migrationBuilder.Sql("""
                    IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_AiProcessingLogs_Operation')
                        ALTER TABLE dbo.AiProcessingLogs DROP CONSTRAINT [CK_AiProcessingLogs_Operation];
                    """);
                migrationBuilder.AddCheckConstraint(
                    name: "CK_AiProcessingLogs_Operation",
                    table: "AiProcessingLogs",
                    sql: "[Operation] IN ('Classify','Draft','Embed')");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            if (ActiveProvider == "Microsoft.EntityFrameworkCore.SqlServer")
            {
                migrationBuilder.DropCheckConstraint(
                    name: "CK_AiProcessingLogs_Operation",
                    table: "AiProcessingLogs");
                migrationBuilder.AddCheckConstraint(
                    name: "CK_AiProcessingLogs_Operation",
                    table: "AiProcessingLogs",
                    sql: "[Operation] IN ('Classify','Draft')");
            }
        }
    }
}
