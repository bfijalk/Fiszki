using Fiszki.Services.Models.Generation;

namespace Fiszki.Components.Pages.Generate;

/// <summary>What the Generate page shows (change refresh-generate-page-with-live-progress, design D5).</summary>
public class GenerateFlashcardsViewState
{
    public SourceInputModel Source { get; set; } = new();
    public GenerationStatusEnum Status { get; set; } = GenerationStatusEnum.Idle;

    /// <summary>The error of a generation that failed before its first flashcard arrived; otherwise null.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Whether the generation failed after flashcards arrived; they stay on the page.</summary>
    public bool BrokeOff { get; set; }

    /// <summary>The number of flashcards the running or last generation asked for.</summary>
    public int RequestedCount { get; set; }

    public List<FlashcardProposalViewModel> Proposals { get; } = new();
    public Guid? ActiveProposalId { get; set; }
    public bool IsSaving { get; set; }

    /// <summary>How many flashcards the last save stored, until the next generation starts.</summary>
    public int? SavedCount { get; set; }

    /// <summary>Why the last save failed; otherwise null.</summary>
    public string? SaveError { get; set; }

    public bool IsRunning => Status is GenerationStatusEnum.Queued or GenerationStatusEnum.Generating;

    public int SelectedCount => Proposals.Count(p => p.Selected);

    /// <summary>
    /// Whether leaving or discarding would lose work: a running generation or selected proposals that are not saved
    /// (spec ai-flashcard-generation, "Confirmation before unsaved work is lost").
    /// </summary>
    public bool HasWorkToLose => IsRunning || SelectedCount > 0;

    /// <summary>
    /// Adds the proposals not yet on the page, in their order, as new unselected view models; those already on the
    /// page keep their instance, their selection and their edits. Returns how many were added.
    /// </summary>
    public int MergeProposals(IEnumerable<FlashcardProposalDto>? incoming)
    {
        if (incoming is null)
        {
            return 0;
        }

        var known = Proposals.Select(p => p.Id).ToHashSet();
        var added = 0;
        foreach (var dto in incoming)
        {
            if (known.Add(dto.Id))
            {
                Proposals.Add(FlashcardProposalViewModel.FromDto(dto));
                added++;
            }
        }
        return added;
    }

    /// <summary>Back to the form: no generation, no proposals, no outcome; the source and the save result stay.</summary>
    public void ResetToForm()
    {
        Status = GenerationStatusEnum.Idle;
        ErrorMessage = null;
        BrokeOff = false;
        RequestedCount = 0;
        Proposals.Clear();
        ActiveProposalId = null;
        SaveError = null;
    }
}
