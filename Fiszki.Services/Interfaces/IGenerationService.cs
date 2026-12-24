using Fiszki.Services.Commands;
using Fiszki.Services.Models.Generation;

namespace Fiszki.Services.Interfaces;

public interface IGenerationService
{
    Task<GenerationJobDto> StartAsync(StartGenerationCommand command, CancellationToken ct = default);
    Task<GenerationStatusDto> GetStatusAsync(Guid jobId, CancellationToken ct = default);

    /// <summary>
    /// Stops a running job: it stays canceled, keeps the proposals that arrived and gets no more, and its AI answer is
    /// closed (change refresh-generate-page-with-live-progress, design D4). Returns the job's state after the cancel,
    /// or null for an unknown job.
    /// </summary>
    Task<GenerationStatusDto?> CancelAsync(Guid jobId, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> SaveProposalsAsync(Guid userId, SaveProposalsCommand command, CancellationToken ct = default);
}
