using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EmailAutomation.Data;

public class DesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("Database__Provider") ?? "SqlServer";
        var options = new DbContextOptionsBuilder<AppDbContext>();
        if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
            options.UseSqlite("Data Source=email-automation.db");
        else
            options.UseSqlServer(Environment.GetEnvironmentVariable("SQLSERVER_CONNECTION_STRING")
                ?? "Server=(localdb)\\MSSQLLocalDB;Database=EmailAutomation;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True");
        return new AppDbContext(options.Options);
    }
}
