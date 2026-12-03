namespace Fiszki.Services.Exceptions;

/// <summary>
/// Sign-in refused because the email had too many failed attempts recently (spec login-throttling).
/// </summary>
public class TooManyAttemptsException : Exception
{
    public const string UserMessage = "Too many failed sign-in attempts. Try again in 15 minutes.";

    public TooManyAttemptsException() : base(UserMessage) { }
}
