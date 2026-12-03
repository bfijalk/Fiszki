namespace Fiszki.Services.Interfaces;

/// <summary>
/// Counts failed sign-in attempts per email and blocks an email after too many of them
/// (spec login-throttling, design D8). Shared by every page that checks a Fiszki password.
/// </summary>
public interface ILoginAttemptLimiter
{
    /// <summary>True while the email is blocked.</summary>
    bool IsBlocked(string email);

    /// <summary>Counts one failed attempt for the email. Does nothing while the email is blocked.</summary>
    void RecordFailure(string email);

    /// <summary>Forgets the failed attempts of the email after a successful sign-in.</summary>
    void Reset(string email);
}
