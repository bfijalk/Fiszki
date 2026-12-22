namespace Fiszki.Services.Models.AiGeneration;

/// <summary>
/// How AI generation was set up at startup, for the website's startup messages (design D11). Holds no key.
/// </summary>
/// <param name="FakeModelRequested">The fake-model setting is on.</param>
/// <param name="FakeModelInUse">The fake model is used: the setting is on and the website runs in test mode.</param>
/// <param name="HasApplicationKey">The application has its own OpenRouter key.</param>
public sealed record AiGenerationSetupStatus(bool FakeModelRequested, bool FakeModelInUse, bool HasApplicationKey)
{
    /// <summary>The configuration key of the fake-model setting.</summary>
    public const string FakeModelSettingName = "OpenRouter:UseFakeModel";
}
