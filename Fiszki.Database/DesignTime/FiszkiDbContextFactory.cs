using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fiszki.Database.DesignTime;

public class FiszkiDbContextFactory : IDesignTimeDbContextFactory<FiszkiDbContext>
{
    /// <summary>The local SQL Server of <c>database/compose.yaml</c>; its password is used only on that local server.</summary>
    public const string LocalConnectionString =
        "Server=localhost,1433;Database=fiszki_dev;User Id=sa;Password=Fiszki-Local-Dev-1;TrustServerCertificate=True";

    public FiszkiDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<FiszkiDbContext>();
        // Design-time connection string: FISZKI_MIGRATION_CS when set, otherwise the local server.
        var cs = Environment.GetEnvironmentVariable("FISZKI_MIGRATION_CS") ?? LocalConnectionString;
        optionsBuilder.UseSqlServer(cs, sql => sql.EnableRetryOnFailure());
        return new FiszkiDbContext(optionsBuilder.Options);
    }
}
