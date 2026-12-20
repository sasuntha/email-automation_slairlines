using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using EmailAutomation.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace EmailAutomation.Tests;

public class SqlServerTests
{
    public sealed class SqlFactAttribute : FactAttribute
    {
        public SqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MAIL_TEST_SQL_INSTANCE")))
                Skip = "Set MAIL_TEST_SQL_INSTANCE to a local test instance with database creation rights.";
        }
    }

    [SqlFact]
    public async Task MigratesAndAllocatesDistinctReferencesUnderContention()
    {
        var connection = new SqlConnectionStringBuilder
        {
            DataSource = Environment.GetEnvironmentVariable("MAIL_TEST_SQL_INSTANCE"),
            InitialCatalog = "MailAutomationTest_" + Guid.NewGuid().ToString("N"),
            IntegratedSecurity = true, TrustServerCertificate = true, Pooling = false
        };
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        await using var db = new AppDbContext(options);
        try
        {
            var migrator = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync("20261209063226_AllowEmbedAiOperation");
            await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.ReferenceCounters (LastValue, Version) VALUES (27, 0)");
            await db.Database.MigrateAsync();
            Assert.Equal(27, (await db.ReferenceCounters.SingleAsync(c => c.Year == 1)).LastValue);
            var values = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
            {
                await using var context = new AppDbContext(options);
                return await new ReferenceNumberGenerator(context, Options.Create(new AutomationOptions())).NextAsync();
            }));
            Assert.Equal(values.Length, values.Distinct().Count());
            var definition = await db.Database.SqlQueryRaw<string>(
                "SELECT definition AS [Value] FROM sys.check_constraints WHERE name = 'CK_OutgoingReplies_SendStatus'").SingleAsync();
            foreach (var status in Enum.GetNames<SendStatus>()) Assert.Contains($"'{status}'", definition);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
