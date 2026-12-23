using Fiszki.Services.Models.Account;
using Fiszki.Services.Models.AiGeneration;

namespace Fiszki.AiGeneration;

/// <summary>
/// Startup messages for developers about AI generation and personal OpenRouter keys (design D11). Logged by the
/// website only: the MCP server registers the same services but never uses them. No message contains a key.
/// </summary>
public static partial class AiGenerationStartup
{
    public static WebApplication LogAiGenerationSetup(this WebApplication app)
    {
        var protection = app.Services.GetRequiredService<UserKeyProtectionStatus>();
        if (protection.Problem is not null)
        {
            Log.OwnKeyProtectionUnavailable(app.Logger, protection.Problem);
        }
        else if (protection.IsTemporary)
        {
            Log.OwnKeyProtectionTemporary(app.Logger, UserKeyProtectionStatus.SettingName);
        }

        var setup = app.Services.GetRequiredService<AiGenerationSetupStatus>();
        if (setup.FakeModelRequested && !setup.FakeModelInUse)
        {
            Log.FakeModelSettingIgnored(app.Logger, AiGenerationSetupStatus.FakeModelSettingName);
        }

        if (setup.FakeModelInUse)
        {
            Log.FakeModelUsed(app.Logger);
        }
        else if (!setup.HasApplicationKey)
        {
            Log.ApplicationKeyMissing(app.Logger);
        }

        return app;
    }

    /// <summary>Startup events (1000 range; change add-application-logging, design D7). No message contains a key.</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 1006, Level = LogLevel.Critical,
            Message = "Saving personal OpenRouter keys is switched off: {Problem} The website runs; users cannot save their own key and saved keys are not used until this is fixed.")]
        public static partial void OwnKeyProtectionUnavailable(ILogger logger, string problem);

        [LoggerMessage(EventId = 1007, Level = LogLevel.Information,
            Message = "Personal OpenRouter keys are encrypted with a temporary key: keys saved now cannot be read after a restart. Set {Setting} to keep them.")]
        public static partial void OwnKeyProtectionTemporary(ILogger logger, string setting);

        [LoggerMessage(EventId = 1008, Level = LogLevel.Warning,
            Message = "{Setting} is ignored: the fake AI model is used only in test mode. AI generation uses OpenRouter.")]
        public static partial void FakeModelSettingIgnored(ILogger logger, string setting);

        [LoggerMessage(EventId = 1009, Level = LogLevel.Information,
            Message = "AI generation uses the fake model (test mode): OpenRouter is not contacted.")]
        public static partial void FakeModelUsed(ILogger logger);

        [LoggerMessage(EventId = 1010, Level = LogLevel.Warning,
            Message = "AI generation needs an OpenRouter key and the application has none: only users who saved their own key on the Account page can generate. Set OpenRouter:ApiKey to give every user a key.")]
        public static partial void ApplicationKeyMissing(ILogger logger);
    }
}
