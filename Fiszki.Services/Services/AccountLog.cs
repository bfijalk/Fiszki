using Microsoft.Extensions.Logging;

namespace Fiszki.Services.Services;

/// <summary>
/// Account events raised by more than one service, declared once so each keeps one name (change
/// add-application-logging, design D7; 2000 range).
/// </summary>
internal static partial class AccountLog
{
    /// <summary>
    /// A saved own key that cannot be decrypted, for example after the encryption key changed. Raised where the
    /// key is read for the Account page and where it is resolved for a generation.
    /// </summary>
    [LoggerMessage(EventId = 2012, Level = LogLevel.Warning,
        Message = "The saved OpenRouter key of user {UserId} cannot be read")]
    public static partial void OwnKeyUnreadable(ILogger logger, Guid userId);
}
