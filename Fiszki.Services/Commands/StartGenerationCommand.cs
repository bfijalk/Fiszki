namespace Fiszki.Services.Commands;

public record StartGenerationCommand
{
    /// <summary>The user who generates: their key, or the application's, is used (spec ai-generation-availability).</summary>
    public required Guid UserId { get; init; }
    public required string SourceText { get; init; }
    public required string Language { get; init; }
    public required int MaxCards { get; init; }
}
