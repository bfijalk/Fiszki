using Fiszki.Services.Models.Generation;

namespace Fiszki.Components.Pages.Generate;

/// <summary>
/// A proposal on the Generate page. It is selected or not: a selected proposal is saved, any other is not (change
/// refresh-generate-page-with-live-progress, design D5; spec ai-flashcard-generation, "Selecting proposals").
/// </summary>
public record FlashcardProposalViewModel
{
    public Guid Id { get; init; }
    public string Front { get; set; } = string.Empty;
    public string Back { get; set; } = string.Empty;
    public string? Example { get; set; }
    public string? Notes { get; set; }
    public bool Selected { get; set; }

    /// <summary>A new proposal is never selected: the user chooses (spec "Nothing selected at first").</summary>
    public static FlashcardProposalViewModel FromDto(FlashcardProposalDto dto) => new()
    {
        Id = dto.Id,
        Front = dto.Front,
        Back = dto.Back,
        Example = dto.Example,
        Notes = dto.Notes,
        Selected = false
    };

    /// <summary>A selected proposal goes to the service as accepted, any other as not accepted.</summary>
    public FlashcardProposalDto ToDto() => new(Id, Front, Back, Example, Notes, IsAccepted: Selected, IsRejected: false);
}
