using Fiszki.Database;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.OpenRouter;
using Microsoft.Extensions.Options;

namespace Fiszki.Services.Services.AiGeneration;

/// <summary>
/// The fake model's availability, used only in the website's test mode (spec ai-generation-availability, "Fake AI
/// model in test mode"; design D6). It never contacts OpenRouter: a key containing <c>rejected</c> is rejected,
/// any other key, or no key, is available. Keys are resolved as in the real service, so the browser tests see
/// the same key sources.
/// </summary>
public sealed class FakeAiGenerationAvailability : IAiGenerationAvailability
{
    /// <summary>The marker that makes the fake reject a key, as OpenRouter rejects any made-up key.</summary>
    public const string RejectedMarker = "rejected";

    private readonly FiszkiDbContext _db;
    private readonly IUserSecretProtector _protector;
    private readonly OpenRouterOptions _options;

    public FakeAiGenerationAvailability(FiszkiDbContext db, IUserSecretProtector protector, IOptions<OpenRouterOptions> options)
    {
        _db = db;
        _protector = protector;
        _options = options.Value;
    }

    public async Task<AiAvailability> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var resolved = await ResolveKeyAsync(userId, ct);
        return new AiAvailability(resolved.Key is null ? AiKeyState.Available : StateOf(resolved.Key), resolved.Source);
    }

    public Task<ResolvedAiKey> ResolveKeyAsync(Guid userId, CancellationToken ct = default) =>
        AiGenerationAvailability.ResolveKey(_db, _protector, _options, userId, ct);

    public Task<AiKeyState> GetKeyStateAsync(string key, CancellationToken ct = default) => Task.FromResult(StateOf(key));

    public Task<AiKeyState> CheckKeyNowAsync(string key, CancellationToken ct = default) => Task.FromResult(StateOf(key));

    public void Report(string key, AiCallRefusal refusal)
    {
        // The fake model never refuses a request, so there is nothing to remember.
    }

    private static AiKeyState StateOf(string key) =>
        key.Contains(RejectedMarker, StringComparison.OrdinalIgnoreCase) ? AiKeyState.Rejected : AiKeyState.Available;
}
