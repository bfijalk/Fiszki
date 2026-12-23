using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Fiszki.Database;

/// <summary>
/// Stores every date as UTC and reads it back with <see cref="DateTimeKind.Utc"/> (change
/// move-database-to-azure-sql, design D3). SQL Server returns <c>datetime2</c> values with an unspecified kind,
/// which would drop the <c>Z</c> from dates in JSON and make <see cref="DateTime.ToUniversalTime"/> shift them by
/// the machine's time zone. A local time is converted to UTC; a time of unspecified kind is taken as UTC.
/// </summary>
public sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Utc
                ? v
                : v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}
