using Fiszki.FunctionalTests.Constants;
using Fiszki.FunctionalTests.PageObjects;
using Fiszki.FunctionalTests.Steps.Base;
using Fiszki.FunctionalTests.Support;
using FluentAssertions;
using Microsoft.Playwright;
using TechTalk.SpecFlow;

namespace Fiszki.FunctionalTests.Steps;

/// <summary>Steps for the Account page (spec account-settings).</summary>
[Binding]
public class AccountSteps : BaseSteps
{
    private readonly ScenarioContext _scenarioContext;

    public AccountSteps(ScenarioContext scenarioContext) : base(scenarioContext) => _scenarioContext = scenarioContext;

    private IPage Page => (IPage)_scenarioContext[TestContextKeys.Page];

    private static LocatorWaitForOptions Visible => new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs };

    /// <summary>Through the menu: a full page load would end the web app login, which lives in the circuit.</summary>
    [When("I open the Account page")]
    public async Task WhenIOpenTheAccountPage()
    {
        await Page.GetByTestId("nav-account").ClickAsync();
        await Page.GetByTestId("account-page").WaitForAsync(Visible);
        await Page.GetByTestId("account-loading").WaitForAsync(new() { State = WaitForSelectorState.Detached, Timeout = TestConstants.Timeouts.ElementWaitMs });
    }

    [Then("I should see my email on the Account page")]
    public async Task ThenIShouldSeeMyEmailOnTheAccountPage()
    {
        var email = Page.GetByTestId("account-email");
        await email.WaitForAsync(Visible);
        (await email.InnerTextAsync()).Should().Be(_scenarioContext[TestContextKeys.TestUserEmail]!.ToString());
    }

    [Then("I should not be able to change my email")]
    public async Task ThenIShouldNotBeAbleToChangeMyEmail()
    {
        var section = Page.GetByTestId("account-email-section");
        (await section.Locator("input, textarea, button, select").CountAsync()).Should().Be(0);
    }

    [When("I save the OpenRouter key {string}")]
    public async Task WhenISaveTheOpenRouterKey(string key)
    {
        var input = Page.GetByTestId("own-key-input");
        await input.WaitForAsync(Visible);
        await Expect(input).ToBeEnabledAsync();
        await input.FillAsync(key);
        await Page.GetByTestId("save-own-key-button").ClickAsync();
        await Page.GetByTestId("own-key-message").WaitForAsync(Visible);
    }

    [Then("I should see the key message {string}")]
    public async Task ThenIShouldSeeTheKeyMessage(string message)
    {
        (await Page.GetByTestId("own-key-message").InnerTextAsync()).Trim().Should().Be(message);
    }

    [Then("I should see that I have not saved a personal OpenRouter key")]
    public async Task ThenIShouldSeeThatIHaveNotSavedAPersonalOpenRouterKey()
    {
        var none = Page.GetByTestId("own-key-none");
        await none.WaitForAsync(Visible);
        (await none.InnerTextAsync()).Trim().Should().Be("You have not saved a personal OpenRouter API key.");
        (await Page.GetByTestId("own-key-input").InputValueAsync()).Should().BeEmpty("the field never keeps a submitted key");
    }

    private async Task ChangePasswordAsync(string current, string next, string confirm)
    {
        var currentInput = Page.GetByTestId("current-password-input");
        await currentInput.WaitForAsync(Visible);
        await Expect(currentInput).ToBeEnabledAsync();
        await currentInput.FillAsync(current);
        await Page.GetByTestId("new-password-input").FillAsync(next);
        await Page.GetByTestId("confirm-password-input").FillAsync(confirm);
        await Page.GetByTestId("change-password-button").ClickAsync();
        await Page.GetByTestId("password-message").WaitForAsync(Visible);
    }

    [When("I change my password to {string}")]
    public Task WhenIChangeMyPasswordTo(string next) =>
        ChangePasswordAsync(_scenarioContext[TestContextKeys.TestUserPassword]!.ToString()!, next, next);

    [When("I change my password from {string} to {string}")]
    public Task WhenIChangeMyPasswordFromTo(string current, string next) => ChangePasswordAsync(current, next, next);

    [When("I change my password to {string} confirmed as {string}")]
    public Task WhenIChangeMyPasswordToConfirmedAs(string next, string confirm) =>
        ChangePasswordAsync(_scenarioContext[TestContextKeys.TestUserPassword]!.ToString()!, next, confirm);

    [When("I choose to keep my connected apps")]
    public async Task WhenIChooseToKeepMyConnectedApps()
    {
        var checkbox = Page.GetByTestId("disconnect-apps-checkbox");
        await Expect(checkbox).ToBeCheckedAsync();
        await checkbox.UncheckAsync();
    }

    [Then("I should see the password message {string}")]
    public async Task ThenIShouldSeeThePasswordMessage(string message)
    {
        (await Page.GetByTestId("password-message").InnerTextAsync()).Trim().Should().Be(message);
    }

    [Then("the password fields should be empty")]
    public async Task ThenThePasswordFieldsShouldBeEmpty()
    {
        foreach (var field in new[] { "current-password-input", "new-password-input", "confirm-password-input" })
        {
            (await Page.GetByTestId(field).InputValueAsync()).Should().BeEmpty($"{field} is emptied after every attempt");
        }
    }

    [When("I log out")]
    public async Task WhenILogOut()
    {
        await Page.GetByTestId("nav-logout").ClickAsync();
        await Page.GetByTestId("nav-login").WaitForAsync(Visible);
    }

    /// <summary>Through the login page object, which waits until the page is interactive before typing.</summary>
    private async Task SubmitLoginAsync(string password)
    {
        var loginPage = GetPage<LoginPage>();
        await loginPage.NavigateAsync();
        await loginPage.EnterEmailAsync(_scenarioContext[TestContextKeys.TestUserEmail]!.ToString()!);
        await loginPage.EnterPasswordAsync(password);
        await loginPage.ClickLoginAsync();
    }

    [Then("I cannot log in with the password {string}")]
    public async Task ThenICannotLogInWithThePassword(string password)
    {
        await SubmitLoginAsync(password);
        var error = Page.GetByTestId("login-error-alert");
        await error.WaitForAsync(Visible);
        (await error.InnerTextAsync()).Should().Contain("Invalid credentials");
    }

    [Then("I can log in with the password {string}")]
    public async Task ThenICanLogInWithThePassword(string password)
    {
        await SubmitLoginAsync(password);
        await Page.WaitForURLAsync(url => !url.Contains("/login"), new() { Timeout = TestConstants.Timeouts.ElementWaitMs });
        await Page.GetByTestId("nav-logout").WaitForAsync(Visible);
    }

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);
}
