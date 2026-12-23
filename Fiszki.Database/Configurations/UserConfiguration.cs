using Fiszki.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fiszki.Database.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <summary>Longest email address the database accepts, the same as the registration validator's limit.</summary>
    public const int EmailMaxLength = 255;

    /// <summary>Case-insensitive collation of the email column.</summary>
    public const string EmailCollation = "SQL_Latin1_General_CP1_CI_AS";

    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("users");
        b.HasKey(u => u.Id);
        // One account per address whatever its letter case: an explicit case-insensitive collation, so the unique
        // index does not depend on the collation the database was created with. The length is the registration
        // limit; SQL Server cannot index nvarchar(max) (change move-database-to-azure-sql, design D2).
        b.Property(u => u.Email)
            .HasMaxLength(EmailMaxLength)
            .UseCollation(EmailCollation)
            .IsRequired();
        b.HasIndex(u => u.Email).IsUnique();
        b.Property(u => u.PasswordHash).IsRequired();
        b.Property(u => u.Role).HasConversion<string>();
        b.Property(u => u.CreatedAt).HasColumnName("created_at");
        b.Property(u => u.UpdatedAt).HasColumnName("updated_at");
        b.Property(u => u.OpenRouterKeyEncrypted);
        b.Property(u => u.OpenRouterKeyLastFour).HasMaxLength(4);
    }
}
