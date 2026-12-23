namespace Fiszki.Components;

/// <summary>
/// The one log event the pages share: an exception a page did not expect while handling an action. The page keeps
/// showing its own message; the log carries the page, a fixed action name and the account id, never what the user
/// typed (spec observability; change add-log-export, design D5 and D7; 7000 range).
/// </summary>
public static partial class PageLog
{
    /// <param name="logger">The page's logger.</param>
    /// <param name="exception">The exception the page caught.</param>
    /// <param name="page">The page's name, such as <c>Account</c>.</param>
    /// <param name="action">A fixed name for what the page was doing, such as <c>SaveOwnKey</c>; never input.</param>
    /// <param name="userId">The account id from the <c>NameIdentifier</c> claim, when a user is signed in. Never the
    /// <c>Name</c> claim, which holds the email address.</param>
    [LoggerMessage(EventId = 7001, Level = LogLevel.Error,
        Message = "Page {Page} failed to {Action} for user {UserId}")]
    public static partial void PageActionFailed(ILogger logger, Exception exception, string page, string action,
        Guid? userId);
}
