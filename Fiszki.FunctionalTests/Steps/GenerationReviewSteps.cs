using System.Text.RegularExpressions;
using Fiszki.FunctionalTests.Constants;
using Fiszki.FunctionalTests.PageObjects;
using Fiszki.FunctionalTests.Steps.Base;
using FluentAssertions;
using Microsoft.Playwright;
using TechTalk.SpecFlow;

namespace Fiszki.FunctionalTests.Steps;

/// <summary>
/// The Generate page while flashcards stream in, selecting proposals, Cancel, and the confirmation before unsaved work
/// is lost (spec ai-flashcard-generation; change refresh-generate-page-with-live-progress, tasks 4.5 and 5.4). The
/// steps hold for the fake model of local runs and for the real model in CI: they never expect an exact number of
/// proposals the model returns.
/// </summary>
[Binding]
public class GenerationReviewSteps : BaseSteps
{
    private const string KeptProposalsKey = "KeptProposals";
    private const string BrowserDialogsKey = "BrowserDialogs";

    private static readonly Regex HeaderPattern = new(@"Generated Flashcards \((\d+) of (\d+) selected\)");

    private readonly ScenarioContext _scenarioContext;
    private FlashcardGenerationPage? _generationPage;

    public GenerationReviewSteps(ScenarioContext scenarioContext) : base(scenarioContext)
    {
        _scenarioContext = scenarioContext;
    }

    private FlashcardGenerationPage GenerationPage => _generationPage ??= GetPage<FlashcardGenerationPage>();
    private IPage Page => GenerationPage.PageInstance;
    private ILocator Proposals => Page.GetByTestId("proposal-item");
    private ILocator Dialog => Page.GetByTestId("confirm-loss-dialog");

    private int RequestedCards => _scenarioContext.TryGetValue("RequestedMaxCards", out var value) ? (int)value : 20;

    private async Task<(int Selected, int Total)> HeaderCountsAsync()
    {
        var header = await Page.GetByTestId("proposals-header").InnerTextAsync();
        var match = HeaderPattern.Match(header);
        match.Success.Should().BeTrue($"the header '{header}' should read 'Generated Flashcards (X of Y selected)'");
        return (int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value));
    }

    // Generating

    [When("I start generating flashcards")]
    public Task WhenIStartGeneratingFlashcards() => GenerationPage.StartGenerationAsync();

    [When("the generation ends")]
    public Task WhenTheGenerationEnds() => GenerationPage.WaitForGenerationEndAsync();

    [Then("I should see the progress count while the flashcards arrive")]
    public async Task ThenIShouldSeeTheProgressCount()
    {
        var count = Page.GetByTestId("generation-progress-count");
        await count.WaitForAsync(new() { Timeout = TestConstants.Timeouts.FlashcardGenerationWaitMs });

        (await count.InnerTextAsync()).Should().MatchRegex($@"^Writing flashcard \d+ of {RequestedCards}$");
        // The bar has no width before the first flashcard, so its value is checked rather than its visibility.
        var percent = await Page.GetByTestId("generation-progress-bar").GetAttributeAsync("aria-valuenow");
        int.Parse(percent!).Should().BeInRange(0, 100);
    }

    [When("at least {int} generated flashcards have arrived")]
    public async Task WhenAtLeastGeneratedFlashcardsHaveArrived(int count)
    {
        await Proposals.Nth(count - 1).WaitForAsync(new() { Timeout = TestConstants.Timeouts.FlashcardGenerationWaitMs });
        (await Page.GetByTestId("generation-progress").IsVisibleAsync())
            .Should().BeTrue("the flashcards appear while the generation is still running");
    }

    [When("I cancel the generation")]
    public async Task WhenICancelTheGeneration()
    {
        await Page.GetByTestId("cancel-generation-button").ClickAsync();
        await Page.GetByTestId("generation-outcome-message").WaitForAsync(new() { Timeout = TestConstants.Timeouts.DefaultWaitMs * 5 });
        _scenarioContext[KeptProposalsKey] = await Proposals.CountAsync();
    }

    [Then("at least {int} generated flashcards should stay on the page")]
    public async Task ThenAtLeastGeneratedFlashcardsShouldStay(int count) =>
        (await Proposals.CountAsync()).Should().BeGreaterThanOrEqualTo(count);

    [Then("no more generated flashcards should arrive")]
    public async Task ThenNoMoreGeneratedFlashcardsShouldArrive()
    {
        var kept = (int)_scenarioContext[KeptProposalsKey];
        await Page.WaitForTimeoutAsync(TestConstants.Timeouts.DefaultWaitMs);

        (await Proposals.CountAsync()).Should().Be(kept, "a canceled generation gets no more flashcards");
        (await Page.GetByTestId("generation-outcome-message").InnerTextAsync()).Should().StartWith("Generation canceled");
    }

    // Selecting

    [Then("no generated flashcard should be selected")]
    public async Task ThenNoGeneratedFlashcardShouldBeSelected()
    {
        var (selected, total) = await HeaderCountsAsync();
        selected.Should().Be(0);
        total.Should().BeGreaterThan(0);
        (await Page.GetByTestId("save-selected-button").IsDisabledAsync()).Should().BeTrue("nothing is selected to save");
    }

    [When("I select {int} generated flashcard")]
    [When("I select {int} generated flashcards")]
    public async Task WhenISelectGeneratedFlashcards(int count)
    {
        var checkboxes = Page.GetByTestId("proposal-checkbox");
        for (var i = 0; i < count; i++)
        {
            await checkboxes.Nth(i).CheckAsync();
        }
    }

    [Then("{int} generated flashcard should be selected")]
    [Then("{int} generated flashcards should be selected")]
    public async Task ThenGeneratedFlashcardsShouldBeSelected(int count)
    {
        (await HeaderCountsAsync()).Selected.Should().Be(count);
        var save = Page.GetByTestId("save-selected-button");
        (await save.InnerTextAsync()).Should().Contain($"Save Selected ({count})");
        (await save.IsDisabledAsync()).Should().BeFalse();
    }

    // The confirmation before unsaved work is lost

    [Then("I should be asked {string}")]
    public async Task ThenIShouldBeAsked(string message)
    {
        await Dialog.WaitForAsync(new() { Timeout = TestConstants.Timeouts.DefaultWaitMs * 2 });
        (await Page.GetByTestId("confirm-loss-message").InnerTextAsync()).Should().Contain(message);
    }

    [When("I choose {string}")]
    public async Task WhenIChoose(string button)
    {
        await Dialog.GetByRole(AriaRole.Button, new() { Name = button, Exact = true }).ClickAsync();
        await Page.WaitForTimeoutAsync(1000);
    }

    [Then("no confirmation should be asked")]
    public async Task ThenNoConfirmationShouldBeAsked() =>
        (await Dialog.CountAsync()).Should().Be(0);

    [Then("the {string} page should be open")]
    public async Task ThenThePageShouldBeOpen(string page)
    {
        var path = page.ToLowerInvariant() == "home" ? "/" : "/" + page.ToLowerInvariant();
        await Page.WaitForURLAsync(url => new Uri(url).AbsolutePath == path,
            new() { Timeout = TestConstants.Timeouts.NavigationTimeoutMs });
    }

    [Then("I should still be on the Generate page with {int} selected flashcard")]
    [Then("I should still be on the Generate page with {int} selected flashcards")]
    public async Task ThenIShouldStillBeOnTheGeneratePage(int selected)
    {
        new Uri(Page.Url).AbsolutePath.Should().Be("/generate");
        (await Dialog.CountAsync()).Should().Be(0, "the dialog closes after Stay");
        (await HeaderCountsAsync()).Selected.Should().Be(selected);
    }

    [Then("I should still be logged in")]
    public async Task ThenIShouldStillBeLoggedIn() =>
        (await Page.GetByTestId("nav-logout").IsVisibleAsync()).Should().BeTrue("Stay keeps the user logged in");

    [When("I reload the page")]
    public async Task WhenIReloadThePage()
    {
        var dialogs = new List<string>();
        _scenarioContext[BrowserDialogsKey] = dialogs;
        Page.Dialog += async (_, dialog) =>
        {
            dialogs.Add(dialog.Type);
            await dialog.DismissAsync();
        };

        try
        {
            // Dismissing the browser's confirmation keeps the page, so the reload does not finish.
            await Page.ReloadAsync(new() { Timeout = 3000 });
        }
        catch (TimeoutException)
        {
        }
    }

    [Then("the browser should have asked before reloading")]
    public async Task ThenTheBrowserShouldHaveAskedBeforeReloading()
    {
        ((List<string>)_scenarioContext[BrowserDialogsKey]).Should().Contain("beforeunload");
        (await Proposals.CountAsync()).Should().BeGreaterThan(0, "staying keeps the proposals");
    }
}
