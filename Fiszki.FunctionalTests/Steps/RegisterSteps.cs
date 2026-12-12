using Fiszki.FunctionalTests.Abstractions;
using Fiszki.FunctionalTests.Constants;
using Fiszki.FunctionalTests.PageObjects;
using Fiszki.FunctionalTests.Steps.Base;
using Fiszki.FunctionalTests.Support;
using FluentAssertions;
using Microsoft.Playwright;
using TechTalk.SpecFlow;

namespace Fiszki.FunctionalTests.Steps;

[Binding]
public class RegisterSteps : BaseSteps
{
    /// <summary>How long the request that starts the page's connection to the server is held.</summary>
    private const int ConnectionDelayMs = 3000;

    private static readonly string[] FormTestIds = ["email-input", "password-input", "password-confirm-input", "register-button"];

    private readonly ScenarioContext _scenarioContext;
    private readonly List<string> _heldConnectionRequests = [];
    private IRegisterPage? _registerPage;

    public RegisterSteps(ScenarioContext scenarioContext) : base(scenarioContext) => _scenarioContext = scenarioContext;

    private IRegisterPage RegisterPage => _registerPage ??= GetPage<RegisterPage>();

    private IPage Page => (IPage)_scenarioContext[TestContextKeys.Page];

    [Given("I am on the Register page")]
    public async Task GivenIAmOnRegisterPage()
    {
        await RegisterPage.NavigateAsync();
    }

    [When("I enter register email \"(.*)\"")]
    [Given("I enter register email \"(.*)\"")]
    public async Task WhenIEnterRegisterEmail(string email)
    {
        await RegisterPage.EnterEmailAsync(email);
    }

    [When("I enter register password \"(.*)\"")]
    [Given("I enter register password \"(.*)\"")]
    public async Task WhenIEnterRegisterPassword(string password)
    {
        await RegisterPage.EnterPasswordAsync(password);
    }

    [When("I enter register confirm password \"(.*)\"")]
    [Given("I enter register confirm password \"(.*)\"")]
    public async Task WhenIEnterRegisterConfirmPassword(string confirmPassword)
    {
        await RegisterPage.EnterConfirmPasswordAsync(confirmPassword);
    }

    [Then("I should see password mismatch message")]
    public async Task ThenIShouldSeePasswordMismatchMessage()
    {
        await Task.Delay(TestConstants.Timeouts.PasswordMismatchWaitMs);
        var messageText = await RegisterPage.PasswordMismatchMessage.InnerTextAsync();
        messageText.Should().Contain(TestConstants.Messages.PasswordMismatch);
    }

    /// <summary>
    /// Holds the request that starts the page's connection to the server. The page sends it as
    /// POST /_blazor/negotiate?negotiateVersion=1 (observed in the browser's network log).
    /// </summary>
    [Given("the Register page connects to the server slowly")]
    public async Task GivenTheRegisterPageConnectsToTheServerSlowly()
    {
        await Page.RouteAsync(url => url.Contains("/_blazor/negotiate"), async route =>
        {
            lock (_heldConnectionRequests) _heldConnectionRequests.Add($"{route.Request.Method} {route.Request.Url}");
            await Task.Delay(ConnectionDelayMs);
            await route.ContinueAsync();
        });
    }

    [When("I open the Register page directly")]
    public async Task WhenIOpenTheRegisterPageDirectly()
    {
        var baseUrl = (string)_scenarioContext[TestContextKeys.BaseUrl];
        await Page.GotoAsync(baseUrl.TrimEnd('/') + TestConstants.Routes.Register);
    }

    [Then("the register form should be disabled")]
    public async Task ThenTheRegisterFormShouldBeDisabled()
    {
        foreach (var testId in FormTestIds)
        {
            (await Page.GetByTestId(testId).IsDisabledAsync()).Should().BeTrue($"{testId} should be disabled until the page is ready");
        }
    }

    /// <summary>Fill and click wait for each element to be enabled, so typing starts as soon as the page is ready.</summary>
    [When("I register a new account as soon as the form is enabled")]
    public async Task WhenIRegisterANewAccountAsSoonAsTheFormIsEnabled()
    {
        var email = $"register-{Guid.NewGuid():N}@example.com";
        const string password = "Secret123";
        var timeout = new LocatorFillOptions { Timeout = TestConstants.Timeouts.ElementWaitMs };

        await Page.GetByTestId("email-input").FillAsync(email, timeout);
        lock (_heldConnectionRequests)
        {
            _heldConnectionRequests.Should().NotBeEmpty("the connection request must have been held, or the scenario did not test the slow connection");
            Console.WriteLine($"[Register] Held connection request: {string.Join(", ", _heldConnectionRequests)}");
        }
        await Page.GetByTestId("password-input").FillAsync(password, timeout);
        await Page.GetByTestId("password-confirm-input").FillAsync(password, timeout);
        await Page.GetByTestId("register-button").ClickAsync();

        _scenarioContext[TestContextKeys.TestUserEmail] = email;
    }

    [Then("I should be logged in on the home page")]
    public async Task ThenIShouldBeLoggedInOnTheHomePage()
    {
        try
        {
            await Page.WaitForURLAsync(url => !url.Contains(TestConstants.Routes.Register),
                new() { Timeout = TestConstants.Timeouts.ElementWaitMs });
        }
        catch (TimeoutException)
        {
            var error = Page.GetByTestId("register-error-alert");
            var message = await error.IsVisibleAsync() ? await error.InnerTextAsync() : "(no error shown)";
            throw new InvalidOperationException($"Registration did not leave the Register page. Error: {message}");
        }

        new Uri(Page.Url).AbsolutePath.Should().Be("/");
        await Page.GetByTestId("nav-logout").WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs });
    }
}
