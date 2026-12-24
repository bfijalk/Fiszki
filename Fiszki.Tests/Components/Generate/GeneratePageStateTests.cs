using FluentAssertions;
using Fiszki.Components.Pages.Generate;
using Fiszki.Services.Models.Generation;
using Xunit;

namespace Fiszki.Tests.Components.Generate;

/// <summary>
/// What the Generate page derives from a generation: merged proposals, progress and outcome texts, and what a
/// selected proposal sends to the service (change refresh-generate-page-with-live-progress, design D5; spec
/// ai-flashcard-generation).
/// </summary>
public class GeneratePageStateTests
{
    private static FlashcardProposalDto Dto(string front) => new(Guid.NewGuid(), front, $"{front} back", $"{front} example", null);

    [Fact]
    public void Merge_AppendsNewProposalsInOrder_AndKeepsTheOnesAlreadyShown()
    {
        var state = new GenerateFlashcardsViewState();
        var first = Dto("a");
        var second = Dto("b");
        state.MergeProposals(new[] { first });
        var shown = state.Proposals[0];
        shown.Selected = true;
        shown.Back = "edited";

        var added = state.MergeProposals(new[] { first, second });

        added.Should().Be(1);
        state.Proposals.Select(p => p.Front).Should().Equal("a", "b");
        state.Proposals[0].Should().BeSameAs(shown, "a poll must not replace what the user sees");
        state.Proposals[0].Selected.Should().BeTrue();
        state.Proposals[0].Back.Should().Be("edited");
    }

    [Fact]
    public void Merge_OfNothing_ChangesNothing()
    {
        var state = new GenerateFlashcardsViewState();

        state.MergeProposals(null).Should().Be(0);
        state.Proposals.Should().BeEmpty();
    }

    [Fact]
    public void NewProposals_AreNotSelected()
    {
        // Spec "Selecting proposals", scenario "Nothing selected at first".
        var state = new GenerateFlashcardsViewState();

        state.MergeProposals(new[] { Dto("a") with { IsAccepted = true }, Dto("b") });

        state.Proposals.Should().OnlyContain(p => !p.Selected);
        state.SelectedCount.Should().Be(0);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ToDto_SendsASelectedProposalAsAccepted_AndNoneAsRejected(bool selected, bool accepted)
    {
        var proposal = FlashcardProposalViewModel.FromDto(Dto("a"));
        proposal.Selected = selected;

        var dto = proposal.ToDto();

        dto.IsAccepted.Should().Be(accepted);
        dto.IsRejected.Should().BeFalse();
        dto.Front.Should().Be("a");
    }

    [Fact]
    public void ResetToForm_KeepsTheSourceText_AndRemovesTheProposals()
    {
        var state = new GenerateFlashcardsViewState { Source = new SourceInputModel("a source text"), BrokeOff = true };
        state.MergeProposals(new[] { Dto("a") });
        state.Status = GenerationStatusEnum.Failed;

        state.ResetToForm();

        state.Source.Text.Should().Be("a source text");
        state.Proposals.Should().BeEmpty();
        state.Status.Should().Be(GenerationStatusEnum.Idle);
        state.BrokeOff.Should().BeFalse();
    }

    // Spec "Progress while generating".

    [Theory]
    [InlineData(0, 5, "Writing flashcard 1 of 5", 0)]
    [InlineData(2, 5, "Writing flashcard 3 of 5", 40)]
    [InlineData(4, 5, "Writing flashcard 5 of 5", 80)]
    [InlineData(5, 5, "Writing flashcard 5 of 5", 100)]
    [InlineData(7, 20, "Writing flashcard 8 of 20", 35)]
    public void Progress_CountsTheCardBeingWritten_AndTheShareThatArrived(int arrived, int requested, string text, int percent)
    {
        GeneratePageTexts.Writing(arrived, requested).Should().Be(text);
        GeneratePageTexts.ProgressPercent(arrived, requested).Should().Be(percent);
    }

    [Fact]
    public void TheStage_IsWaitingUntilTheFirstCardArrives()
    {
        GeneratePageTexts.Stage(0).Should().Be("Waiting for the AI's answer");
        GeneratePageTexts.Stage(1).Should().Be("The AI is writing your flashcards");
    }

    [Theory]
    [InlineData(8, "0:08")]
    [InlineData(75, "1:15")]
    public void Elapsed_IsMinutesAndSeconds(int seconds, string text) =>
        GeneratePageTexts.Elapsed(TimeSpan.FromSeconds(seconds)).Should().Be(text);

    // Spec "Completed generation", "Cancel keeps the flashcards that arrived", "Generation that breaks off keeps its
    // flashcards", "Saving the selected proposals".

    [Theory]
    [InlineData(5, 5, "Generation completed: 5 flashcards.")]
    [InlineData(18, 20, "Generation completed: 18 flashcards (20 requested).")]
    [InlineData(1, 1, "Generation completed: 1 flashcard.")]
    public void Completed_SaysHowManyArrived_AndHowManyWereRequestedWhenFewer(int arrived, int requested, string text) =>
        GeneratePageTexts.Completed(arrived, requested).Should().Be(text);

    [Theory]
    [InlineData(0, 5, "Generation canceled.")]
    [InlineData(2, 5, "Generation canceled: 2 of 5 flashcards arrived. You can still select and save them.")]
    public void Canceled_SaysWhatWasKept(int arrived, int requested, string text) =>
        GeneratePageTexts.Canceled(arrived, requested).Should().Be(text);

    [Fact]
    public void BrokeOff_IsTheWarningOfTheSpec() =>
        GeneratePageTexts.BrokeOff(12, 20).Should().Be("AI stopped after 12 of 20 flashcards. You can save these or try again.");

    [Theory]
    [InlineData(1, "Saved 1 flashcard.")]
    [InlineData(2, "Saved 2 flashcards.")]
    public void Saved_SaysHowMany(int count, string text) => GeneratePageTexts.Saved(count).Should().Be(text);

    [Fact]
    public void TheFailureText_IsTheOneOfTheSpec() =>
        GeneratePageTexts.GenerationFailed.Should().Be(Fiszki.Services.Services.GenerationService.FailedMessage);
}
