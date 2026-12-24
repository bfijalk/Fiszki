using Microsoft.AspNetCore.Components;

namespace Fiszki.Components.Pages.Generate;

public partial class ProposalsSection : ComponentBase
{
    [Parameter, EditorRequired] public IReadOnlyList<FlashcardProposalViewModel> Proposals { get; set; } = null!;
    [Parameter, EditorRequired] public SelectionStats SelectionStats { get; set; } = null!;

    /// <summary>True while the generation runs or the selection is being saved: the proposals can only be read.</summary>
    [Parameter] public bool Disabled { get; set; }

    [Parameter] public bool IsSaving { get; set; }
    [Parameter] public EventCallback OnBulkAccept { get; set; }
    [Parameter] public EventCallback OnSaveSelected { get; set; }
    [Parameter] public EventCallback<FlashcardProposalViewModel> OnToggleSelected { get; set; }
    [Parameter] public EventCallback<FlashcardProposalViewModel> OnEdit { get; set; }
}
