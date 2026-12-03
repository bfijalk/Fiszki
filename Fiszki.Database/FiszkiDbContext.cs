using Microsoft.EntityFrameworkCore;

namespace Fiszki.Database;

/// <summary>
/// Application DbContext with entity sets. Configuration is in separate classes implementing IEntityTypeConfiguration.
/// </summary>
public class FiszkiDbContext : DbContext
{
    /// <summary>Longest OAuth client id the database accepts (a client metadata document URL).</summary>
    public const int ClientIdMaxLength = 400;

    public FiszkiDbContext(DbContextOptions<FiszkiDbContext> options) : base(options) { }

    public DbSet<Entities.User> Users => Set<Entities.User>();
    public DbSet<Entities.Flashcard> Flashcards => Set<Entities.Flashcard>();
    public DbSet<Entities.LearningProgress> LearningProgress => Set<Entities.LearningProgress>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("citext");
        modelBuilder.HasPostgresExtension("pgcrypto"); // enable later if needed for db-generated UUIDs
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FiszkiDbContext).Assembly);
        // OAuth clients, authorizations, scopes and tokens of the OpenIddict authorization server.
        modelBuilder.UseOpenIddict();
        // Client ids are URLs of client metadata documents, longer than OpenIddict's default of 100.
        modelBuilder.Entity<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreApplication>()
            .Property(a => a.ClientId)
            .HasMaxLength(ClientIdMaxLength);
        base.OnModelCreating(modelBuilder);
    }
}
