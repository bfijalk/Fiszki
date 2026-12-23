using Fiszki.FunctionalTests.Constants;
using Fiszki.FunctionalTests.Steps.Base;
using Fiszki.FunctionalTests.Support;
using FluentAssertions;
using Microsoft.Playwright;
using TechTalk.SpecFlow;

namespace Fiszki.FunctionalTests.Steps;

/// <summary>Steps for AI generation that is not available (spec ai-generation-availability).</summary>
[Binding]
public class AiAvailabilitySteps : BaseSteps
{
    private readonly ScenarioContext _scenarioContext;

    public AiAvailabilitySteps(ScenarioContext scenarioContext) : base(scenarioContext) => _scenarioContext = scenarioContext;

    private IPage Page => (IPage)_scenarioContext[TestContextKeys.Page];

    private static LocatorWaitForOptions Visible => new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs };

    [Then("I should see that AI generation is not available")]
    public async Task ThenIShouldSeeThatAiGenerationIsNotAvailable()
    {
        var notice = Page.GetByTestId("ai-unavailable-notice");
        await notice.WaitForAsync(Visible);
        (await notice.GetByTestId("ai-unavailable-heading").InnerTextAsync()).Trim().Should().Be("AI generation is not available");
        (await notice.GetByTestId("ai-unavailable-manual-hint").InnerTextAsync()).Trim().Should().Be("You can still create flashcards manually.");
        (await notice.GetByTestId("create-manually-from-generate-button").InnerTextAsync()).Trim().Should().Be("Create flashcard manually");
    }

    [Then("the reason should be {string}")]
    public async Task ThenTheReasonShouldBe(string reason)
    {
        var text = await Page.GetByTestId("ai-unavailable-notice").GetByTestId("ai-unavailable-reason").InnerTextAsync();
        text.Trim().Should().Be(reason);
        (await Page.GetByTestId("ai-unavailable-account-link").First.GetAttributeAsync("href")).Should().Be("account");
    }

    [Then("I should not be able to start a generation")]
    public async Task ThenIShouldNotBeAbleToStartAGeneration()
    {
        (await Page.GetByTestId("source-text-input").CountAsync()).Should().Be(0);
        (await Page.GetByTestId("generate-flashcards-button").CountAsync()).Should().Be(0);
    }

    [When("I click Create flashcard manually")]
    public async Task WhenIClickCreateFlashcardManually()
    {
        await Page.GetByTestId("create-manually-from-generate-button").ClickAsync();
        await Page.WaitForURLAsync(url => url.Contains("/flashcards"), new() { Timeout = TestConstants.Timeouts.ElementWaitMs });
    }

    [Then("the create card form should be blank")]
    public async Task ThenTheCreateCardFormShouldBeBlank()
    {
        (await Page.GetByTestId("question-front-input").InputValueAsync()).Should().BeEmpty();
        (await Page.GetByTestId("answer-back-input").InputValueAsync()).Should().BeEmpty();
        // The page drops the query after it has opened the dialog, so wait for it rather than read the address once.
        await Page.WaitForURLAsync(url => !url.Contains("create=manual"), new() { Timeout = TestConstants.Timeouts.ElementWaitMs });
        Page.Url.Should().NotContain("create=manual", "the address drops the query so a reload does not reopen the dialog");
    }

    [Then("Generate More Cards should be disabled with the reason {string}")]
    public async Task ThenGenerateMoreCardsShouldBeDisabledWithTheReason(string reason)
    {
        var button = Page.GetByTestId("generate-more-cards-button");
        await button.WaitForAsync(Visible);
        await Assertions.Expect(button).ToBeDisabledAsync();
        var text = await Page.GetByTestId("flashcards-ai-unavailable").GetByTestId("ai-unavailable-reason").InnerTextAsync();
        text.Trim().Should().Be(reason);
        await Assertions.Expect(Page.GetByTestId("add-manual-card-button")).ToBeEnabledAsync();
    }
}
