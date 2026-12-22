using Fiszki.Services.Models.Account;
using Fiszki.Services.Models.AiGeneration;

namespace Fiszki.AiGeneration;

/// <summary>
/// Startup messages for developers about AI generation and personal OpenRouter keys (design D11). Logged by the
/// website only: the MCP server registers the same services but never uses them. No message contains a key.
/// </summary>
public static class AiGenerationStartup
{
    public static WebApplication LogAiGenerationSetup(this WebApplication app)
    {
        var protection = app.Services.GetRequiredService<UserKeyProtectionStatus>();
        if (protection.Problem is not null)
        {
            app.Logger.LogCritical(
                "Saving personal OpenRouter keys is switched off: {Problem} The website runs; users cannot save their own key and saved keys are not used until this is fixed.",
                protection.Problem);
        }
        else if (protection.IsTemporary)
        {
            app.Logger.LogInformation(
                "Personal OpenRouter keys are encrypted with a temporary key: keys saved now cannot be read after a restart. Set {Setting} to keep them.",
                UserKeyProtectionStatus.SettingName);
        }

        var setup = app.Services.GetRequiredService<AiGenerationSetupStatus>();
        if (setup.FakeModelRequested && !setup.FakeModelInUse)
        {
            app.Logger.LogWarning(
                "{Setting} is ignored: the fake AI model is used only in test mode. AI generation uses OpenRouter.",
                AiGenerationSetupStatus.FakeModelSettingName);
        }

        if (setup.FakeModelInUse)
        {
            app.Logger.LogInformation("AI generation uses the fake model (test mode): OpenRouter is not contacted.");
        }
        else if (!setup.HasApplicationKey)
        {
            app.Logger.LogWarning(
                "AI generation needs an OpenRouter key and the application has none: only users who saved their own key on the Account page can generate. Set OpenRouter:ApiKey to give every user a key.");
        }

        return app;
    }
}
