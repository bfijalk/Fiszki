using Microsoft.Extensions.Logging;

namespace Fiszki.Services.Hosting;

/// <summary>
/// Startup events both hosts write about their database, declared once so that each event has one name across the
/// website and the MCP server (spec observability, "Log events have stable names"; change add-log-export, design D5
/// and D7; 1000 range). Here and not in a host, because the hosts share only Fiszki.Services and Fiszki.Database.
/// </summary>
public static partial class StartupLog
{
    [LoggerMessage(EventId = 1001, Level = LogLevel.Information,
        Message = "Test mode: the in-memory test database is used instead of SQL Server")]
    public static partial void TestDatabaseUsed(ILogger logger);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Information, Message = "The database can be reached")]
    public static partial void DatabaseReachable(ILogger logger);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Error,
        Message = "The database cannot be reached: everything that reads or writes Fiszki data fails until it can")]
    public static partial void DatabaseUnreachable(ILogger logger);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Critical, Message = "The database could not be initialised")]
    public static partial void DatabaseInitializationFailed(ILogger logger, Exception exception);
}
