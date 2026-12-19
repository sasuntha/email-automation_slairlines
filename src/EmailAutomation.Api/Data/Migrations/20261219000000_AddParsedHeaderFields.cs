using System;
using EmailAutomation.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmailAutomation.Data.Migrations
{
    /// <summary>
    /// Adds the parsed transport header columns (AutoSubmitted, Precedence, ListId,
    /// XAutoResponseSuppress) used by the safety filter and threading, and widens the
    /// SendStatus check constraint to include Cancelled, which the send-time kill switch writes.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261219000000_AddParsedHeaderFields")]
    public partial class AddParsedHeaderFields : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AutoSubmitted",
                table: "Emails",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Precedence",
                table: "Emails",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ListId",
                table: "Emails",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "XAutoResponseSuppress",
                table: "Emails",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            // CK_OutgoingReplies_SendStatus must accept Cancelled: the send-time kill switch and the
            // human-handling cancellations write it. Guarded so re-runs and other providers are safe.
            migrationBuilder.Sql(@"IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutgoingReplies_SendStatus')
    ALTER TABLE dbo.OutgoingReplies DROP CONSTRAINT [CK_OutgoingReplies_SendStatus];");
            migrationBuilder.Sql(@"IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutgoingReplies_SendStatus')
    ALTER TABLE dbo.OutgoingReplies ADD CONSTRAINT [CK_OutgoingReplies_SendStatus]
        CHECK ([SendStatus] IN ('Pending','DraftCreated','Sending','Sent','SendUnknown','Failed','Cancelled'));");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "AutoSubmitted", table: "Emails");
            migrationBuilder.DropColumn(name: "Precedence", table: "Emails");
            migrationBuilder.DropColumn(name: "ListId", table: "Emails");
            migrationBuilder.DropColumn(name: "XAutoResponseSuppress", table: "Emails");

            migrationBuilder.Sql(@"IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutgoingReplies_SendStatus')
    ALTER TABLE dbo.OutgoingReplies DROP CONSTRAINT [CK_OutgoingReplies_SendStatus];");
            migrationBuilder.Sql(@"IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutgoingReplies_SendStatus')
    ALTER TABLE dbo.OutgoingReplies ADD CONSTRAINT [CK_OutgoingReplies_SendStatus]
        CHECK ([SendStatus] IN ('Pending','DraftCreated','Sending','Sent','SendUnknown','Failed'));");
        }
    }
}
