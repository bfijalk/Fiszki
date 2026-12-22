using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Fiszki.Services.Commands;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Services;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Services.OpenRouter;
using Fiszki.Services.Services.AiGeneration;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Models.Account;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Hosting;

namespace Fiszki.Services;

public static class DependencyInjection
{
    public static IServiceCollection AddFiszkiServices(
        this IServiceCollection services,
        IConfiguration configuration,
        FiszkiServicesHostOptions hostOptions)
    {
        services.AddSingleton(hostOptions);

        // Configure OpenRouter options
        services.Configure<OpenRouterOptions>(configuration.GetSection("OpenRouter"));

        // Encryption of the OpenRouter keys users save (design D7). Decided once, here: an unusable key must
        // not stop either host from starting.
        var (userKeyProtector, userKeyProtectionStatus) =
            UserKeyProtection.Load(configuration[UserKeyProtectionStatus.SettingName], hostOptions);
        services.AddSingleton(userKeyProtectionStatus);
        services.AddSingleton<IUserSecretProtector>(userKeyProtector);

        // Validators
        services.AddScoped<IValidator<RegisterUserCommand>, Validation.RegisterUserCommandValidator>();
        services.AddScoped<IValidator<LoginCommand>, Validation.LoginCommandValidator>();
        services.AddScoped<IValidator<ChangePasswordCommand>, Validation.ChangePasswordCommandValidator>();
        services.AddScoped<IValidator<CreateFlashcardCommand>, Validation.CreateFlashcardCommandValidator>();
        services.AddScoped<IValidator<UpdateFlashcardCommand>, Validation.UpdateFlashcardCommandValidator>();
        services.AddScoped<IValidator<StartGenerationCommand>, Validation.StartGenerationCommandValidator>();
        services.AddScoped<IValidator<SaveProposalsCommand>, Validation.SaveProposalsCommandValidator>();

        // Services
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ILoginAttemptLimiter, LoginAttemptLimiter>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IFlashcardService, FlashcardService>();
        services.AddScoped<IGenerationService, GenerationService>();
        services.AddScoped<ILeaderboardService, LeaderboardService>();
        services.AddScoped<IUserFlashcardsService, UserFlashcardsService>();
        services.AddScoped<IUserOpenRouterKeyService, UserOpenRouterKeyService>();

        // Test Data Seeder (for test mode)
        services.AddScoped<TestDataSeeder>();

        // OpenRouter Services
        services.AddHttpClient<OpenRouterChatService>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<OpenRouterOptions>>().Value;
            client.BaseAddress = options.BaseUri;
            client.Timeout = options.RequestTimeout;
        });
        
        services.AddScoped<IOpenRouterChatService, OpenRouterChatService>();

        // AI availability: which key a user's generation uses and its state (design D3, D4). The fake model is
        // honored only in the website's test mode (design D6).
        var fakeModelRequested = configuration.GetValue<bool>(AiGenerationSetupStatus.FakeModelSettingName);
        var useFakeModel = fakeModelRequested && hostOptions.IsTestMode;
        services.AddSingleton(new AiGenerationSetupStatus(
            fakeModelRequested, useFakeModel, !string.IsNullOrWhiteSpace(configuration["OpenRouter:ApiKey"])));
        services.AddSingleton<AiKeyStateCache>();
        if (useFakeModel)
        {
            services.AddScoped<IAiGenerationAvailability, FakeAiGenerationAvailability>();
            services.AddScoped<IFlashcardProposalGenerator, FakeFlashcardProposalGenerator>();
        }
        else
        {
            services.AddScoped<IAiGenerationAvailability, AiGenerationAvailability>();
            services.AddScoped<IFlashcardProposalGenerator, OpenRouterFlashcardProposalGenerator>();
        }

        return services;
    }
}
