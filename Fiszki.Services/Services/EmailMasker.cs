namespace Fiszki.Services.Services;

/// <summary>
/// Masks email addresses so the leaderboard and the logs never expose a full address (spec observability, "How
/// users are identified in logs").
/// </summary>
internal static class EmailMasker
{
    private const string MaskText = "***";
    private const int MaxVisibleChars = 2;

    /// <summary>What <see cref="MaskForLog"/> writes for a value that is not an email address.</summary>
    public const string NotAnEmail = "(not an email)";

    /// <summary>
    /// Keeps up to the first two characters of the local part, replaces the rest with "***" and keeps
    /// the domain: "jan.kowalski@example.com" becomes "ja***@example.com". The local part is never
    /// shown in full, so one- and two-character local parts keep fewer characters.
    /// </summary>
    public static string Mask(string email)
    {
        if (string.IsNullOrEmpty(email))
        {
            return MaskText;
        }

        var at = email.LastIndexOf('@');
        var local = at >= 0 ? email[..at] : email;
        var domain = at >= 0 ? email[at..] : string.Empty;

        var visible = Math.Min(MaxVisibleChars, Math.Max(local.Length - 1, 0));
        return local[..visible] + MaskText + domain;
    }

    /// <summary>
    /// The form of an address that may appear in a log: <see cref="Mask"/> for a well-formed address, and
    /// <see cref="NotAnEmail"/> for any other value, so that a password typed into the email field never reaches
    /// a log, not even its first characters (change add-log-export, design D6).
    /// </summary>
    public static string MaskForLog(string? value) =>
        IsWellFormedAddress(value) ? Mask(value!) : NotAnEmail;

    /// <summary>
    /// One <c>@</c>, a non-empty local part, a domain with a dot that neither starts nor ends it, and no white
    /// space or control character anywhere. Deliberately simple: anything doubtful is treated as not an address.
    /// </summary>
    private static bool IsWellFormedAddress(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return false;
        }

        var at = value.IndexOf('@');
        if (at <= 0 || at != value.LastIndexOf('@'))
        {
            return false;
        }

        var domain = value[(at + 1)..];
        var dot = domain.IndexOf('.');
        return dot > 0 && !domain.EndsWith('.');
    }
}
