using FluentAssertions;
using Fiszki.Components.Pages.Generate;
using Xunit;

namespace Fiszki.Tests.Components.Generate;

/// <summary>
/// The texts of the confirmation dialog, as the spec's scenarios state them (spec ai-flashcard-generation, "Text of the
/// confirmation"; change refresh-generate-page-with-live-progress, design D7).
/// </summary>
public class ConfirmLossTextTests
{
    [Fact]
    public void ARunningGenerationBeforeTheFirstFlashcard() =>
        ConfirmLossText.For(LossAction.Leave, running: true, arrived: 0, requested: 20, selected: 0)
            .Should().Be(new ConfirmLossText("Generation is still running. If you leave, it stops.", "Leave page"));

    [Fact]
    public void ARunningGeneration() =>
        ConfirmLossText.For(LossAction.Leave, running: true, arrived: 7, requested: 20, selected: 0)
            .Should().Be(new ConfirmLossText(
                "Generation is still running (7 of 20 so far). If you leave, it stops and these flashcards will be lost.",
                "Leave page"));

    [Fact]
    public void SelectedProposals_WhenLeaving() =>
        ConfirmLossText.For(LossAction.Leave, running: false, arrived: 5, requested: 5, selected: 3)
            .Should().Be(new ConfirmLossText(
                "You have 3 selected flashcards that are not saved. If you leave, they will be lost.", "Leave page"));

    [Fact]
    public void OneSelectedProposal() =>
        ConfirmLossText.For(LossAction.Leave, running: false, arrived: 5, requested: 5, selected: 1)
            .Message.Should().Be("You have 1 selected flashcard that is not saved. If you leave, it will be lost.");

    [Fact]
    public void SelectedProposals_WhenGeneratingAgain() =>
        ConfirmLossText.For(LossAction.Discard, running: false, arrived: 5, requested: 5, selected: 3)
            .Should().Be(new ConfirmLossText(
                "You have 3 selected flashcards that are not saved. If you continue, they will be lost.", "Discard"));
}
