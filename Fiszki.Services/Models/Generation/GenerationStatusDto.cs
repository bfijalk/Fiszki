namespace Fiszki.Services.Models.Generation;

/// <summary>
/// The state of a generation job. <see cref="Proposals"/> holds the proposals that arrived so far, in order, for every
/// state: while the job runs, after Cancel and after a failure part way (change
/// refresh-generate-page-with-live-progress, design D4). <see cref="RequestedCount"/> is the number of cards asked for.
/// </summary>
public record GenerationStatusDto(
    Guid JobId,
    GenerationStatusEnum Status,
    int ProposalsGenerated,
    IReadOnlyCollection<FlashcardProposalDto>? Proposals,
    string? Error,
    GenerationFailureKind? FailureKind = null,
    int RequestedCount = 0
);
