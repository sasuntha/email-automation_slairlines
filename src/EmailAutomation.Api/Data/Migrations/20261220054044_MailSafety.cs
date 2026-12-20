using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmailAutomation.Data.Migrations
{
    /// <inheritdoc />
    public partial class MailSafety : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "FaqQuestionId",
                table: "OutgoingReplies",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SendStartedAt",
                table: "OutgoingReplies",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AutoResponseSuppress",
                table: "Emails",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AutoSubmitted",
                table: "Emails",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FolderCheckedAt",
                table: "Emails",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ListId",
                table: "Emails",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ObservationOnly",
                table: "Emails",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Precedence",
                table: "Emails",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UniqueText",
                table: "Emails",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.Sql("""
                IF COLUMNPROPERTY(OBJECT_ID(N'dbo.ReferenceCounters'), 'Year', 'IsIdentity') = 1
                BEGIN
                    ALTER TABLE dbo.ReferenceCounters ADD CalendarYear int NULL;
                    EXEC(N'UPDATE dbo.ReferenceCounters SET CalendarYear = [Year]');
                    EXEC(N'ALTER TABLE dbo.ReferenceCounters ALTER COLUMN CalendarYear int NOT NULL');
                    ALTER TABLE dbo.ReferenceCounters DROP CONSTRAINT PK_ReferenceCounters;
                    ALTER TABLE dbo.ReferenceCounters DROP COLUMN [Year];
                    EXEC sys.sp_rename N'dbo.ReferenceCounters.CalendarYear', N'Year', N'COLUMN';
                    EXEC(N'ALTER TABLE dbo.ReferenceCounters ADD CONSTRAINT PK_ReferenceCounters PRIMARY KEY ([Year])');
                END
                IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutgoingReplies_SendStatus' AND parent_object_id = OBJECT_ID(N'dbo.OutgoingReplies'))
                    ALTER TABLE dbo.OutgoingReplies DROP CONSTRAINT CK_OutgoingReplies_SendStatus;
                IF EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.OutgoingReplies')
                    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.OutgoingReplies'), 'SendStatus', 'ColumnId') AND name = N'MS_Description')
                    EXEC sys.sp_updateextendedproperty @name=N'MS_Description',
                        @value=N'Pending, DraftCreated, Sending, Sent, SendUnknown, Failed, Cancelled. Verify uncertain sends before retrying.',
                        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'OutgoingReplies',
                        @level2type=N'COLUMN', @level2name=N'SendStatus';
                """);
            migrationBuilder.AddCheckConstraint(
                name: "CK_OutgoingReplies_SendStatus",
                table: "OutgoingReplies",
                sql: "[SendStatus] IN ('Pending','DraftCreated','Sending','Sent','SendUnknown','Failed','Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OutgoingReplies_SendStatus",
                table: "OutgoingReplies");

            migrationBuilder.DropColumn(
                name: "FaqQuestionId",
                table: "OutgoingReplies");

            migrationBuilder.DropColumn(
                name: "SendStartedAt",
                table: "OutgoingReplies");

            migrationBuilder.DropColumn(
                name: "AutoResponseSuppress",
                table: "Emails");

            migrationBuilder.DropColumn(
                name: "AutoSubmitted",
                table: "Emails");

            migrationBuilder.DropColumn(
                name: "FolderCheckedAt",
                table: "Emails");

            migrationBuilder.DropColumn(
                name: "ListId",
                table: "Emails");

            migrationBuilder.DropColumn(
                name: "ObservationOnly",
                table: "Emails");

            migrationBuilder.DropColumn(
                name: "Precedence",
                table: "Emails");

            migrationBuilder.DropColumn(
                name: "UniqueText",
                table: "Emails");
        }
    }
}
