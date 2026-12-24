using System.Diagnostics;
using System.Security.Claims;
using Fiszki.Components.Pages.Generate;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.Generation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;

namespace Fiszki.Components.Pages;

/// <summary>
/// The Generate page: the source form, a generation followed as it streams, and the review and saving of its proposals
/// (spec ai-flashcard-generation; change refresh-generate-page-with-live-progress, design D5 to D7).
/// </summary>
public partial class GeneratePage : ComponentBase, IDisposable
{
    /// <summary>How often the page reads a running job's status: a read from memory (design D5).</summary>
    private const int PollIntervalMs = 500;

    [Inject] private IGenerationService GenerationService { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthStateProvider { get; set; } = default!;
    [Inject] private IAiGenerationAvailability AiAvailability { get; set; } = default!;
    [Inject] private ILogger<GeneratePage> Logger { get; set; } = default!;

    private readonly GenerateFlashcardsViewState _state = new();
    private readonly Stopwatch _elapsed = new();
    private CancellationTokenSource? _pollCts;
    private Guid? _jobId;

    /// <summary>The open confirmation dialog and the decision it waits for; null when none is open (design D7).</summary>
    private PendingConfirmation? _pendingConfirmation;

    private sealed record PendingConfirmation(LossAction Action, TaskCompletionSource<bool> Decision);

    /// <summary>
    /// Set once the user confirmed leaving. The page lives until the next page has rendered, and that page may navigate
    /// again at once (the Logout page goes on to Home): such a navigation must not ask a second time.
    /// </summary>
    private bool _leaving;

    /// <summary>The dialog's text, from the current state, so the count goes on while the generation runs.</summary>
    private ConfirmLossText ConfirmationText(LossAction action) =>
        ConfirmLossText.For(action, _state.IsRunning, _state.Proposals.Count, _state.RequestedCount, _state.SelectedCount);

    /// <summary>Whether the user can generate with AI, and why not (spec ai-generation-availability).</summary>
    private AiAvailability? _availability;
    private bool _isCheckingAvailability = true;

    private bool AiUnavailable => _availability is { CanGenerate: false };

    protected override async Task OnInitializedAsync()
    {
        await RefreshAvailabilityAsync();
        _isCheckingAvailability = false;
    }

    /// <summary>
    /// Reads the user's AI availability. When it cannot be read, the form stays usable: a failing generation then
    /// shows its own error.
    /// </summary>
    private async Task RefreshAvailabilityAsync()
    {
        Guid? userId = null;
        try
        {
            userId = await GetUserIdAsync();
            _availability = userId is null ? null : await AiAvailability.GetAsync(userId.Value);
        }
        catch (Exception ex)
        {
            PageLog.PageActionFailed(Logger, ex, "Generate", "LoadAiAvailability", userId);
            _availability = null;
        }
    }

    /// <summary>The way to manual creation: the Flashcards page with its dialog open (spec "Way to manual creation").</summary>
    private void HandleCreateManually() => NavigationManager.NavigateTo("/flashcards?create=manual");

    private async Task HandleGenerateSubmit()
    {
        if (!await ConfirmLossAsync(LossAction.Discard))
        {
            return;
        }

        StopPolling();
        _state.ResetToForm();
        _state.SavedCount = null;
        _state.Status = GenerationStatusEnum.Queued;
        _state.RequestedCount = _state.Source.MaxCards;
        _elapsed.Restart();

        try
        {
            var userId = await GetUserIdAsync();
            if (userId is null)
            {
                ShowError("Unable to determine current user. Please re-login.");
                return;
            }

            var job = await GenerationService.StartAsync(new StartGenerationCommand
            {
                UserId = userId.Value,
                SourceText = _state.Source.Text,
                Language = _state.Source.Language,
                MaxCards = _state.Source.MaxCards
            });

            _jobId = job.JobId;
            _pollCts = new CancellationTokenSource();
            await PollGenerationStatus(job.JobId, _pollCts.Token);
        }
        catch (AiGenerationUnavailableException ex)
        {
            // The key became unusable since the page was opened: show why instead of starting (spec "Generation is
            // not started without an available key").
            _availability = ex.Availability;
            _state.ResetToForm();
            _elapsed.Stop();
        }
        catch (FluentValidation.ValidationException ex)
        {
            // Expected: the service has logged the refused generation (change add-application-logging, design D5).
            ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            await LogPageActionFailedAsync(ex, "StartGeneration");
            ShowError(GeneratePageTexts.GenerationFailed);
        }
    }

    /// <summary>
    /// Reads the job's status until it ends, showing every change: an event handler renders only when it starts and
    /// when it ends, so each poll renders itself (design D5).
    /// </summary>
    private async Task PollGenerationStatus(Guid jobId, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var status = await GenerationService.GetStatusAsync(jobId, ct);
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                await ApplyStatusAsync(status);

                // The generation ended while the dialog asked about it, and nothing selected is left to lose: the
                // action the user asked for goes on (spec: no dialog without work to lose).
                if (_pendingConfirmation is not null && !_state.HasWorkToLose)
                {
                    ResolveConfirmation(true);
                }

                StateHasChanged();
                if (!_state.IsRunning)
                {
                    break;
                }

                await Task.Delay(PollIntervalMs, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Cancel, a new generation or leaving the page stopped the polling; whoever stopped it shows the result.
        }
        catch (Exception ex)
        {
            await LogPageActionFailedAsync(ex, "PollGeneration");
            ShowError(GeneratePageTexts.GenerationFailed);
        }
    }

    /// <summary>Shows a job's status: its new proposals, and how it ended once it has.</summary>
    private async Task ApplyStatusAsync(GenerationStatusDto status)
    {
        _state.MergeProposals(status.Proposals);
        if (status.RequestedCount > 0)
        {
            _state.RequestedCount = status.RequestedCount;
        }

        if (status.Status == GenerationStatusEnum.Failed)
        {
            await ShowFailureAsync(status);
        }
        else
        {
            _state.Status = status.Status;
        }

        if (!_state.IsRunning)
        {
            _elapsed.Stop();
        }
    }

    /// <summary>
    /// A rejected key or missing credits turn the page into the unavailable notice; a failure after flashcards arrived
    /// keeps them with the break-off warning; any other failure shows the job's error with Try Again (spec "Failed
    /// generation shows an error", "Generation that breaks off keeps its flashcards").
    /// </summary>
    private async Task ShowFailureAsync(GenerationStatusDto status)
    {
        if (status.FailureKind is GenerationFailureKind.KeyRejected or GenerationFailureKind.NoCredits)
        {
            await RefreshAvailabilityAsync();
            if (AiUnavailable)
            {
                _state.ResetToForm();
                return;
            }
        }

        _state.Status = GenerationStatusEnum.Failed;
        if (_state.Proposals.Count > 0)
        {
            _state.BrokeOff = true;
            _state.ErrorMessage = null;
        }
        else
        {
            _state.ErrorMessage = status.Error ?? GeneratePageTexts.GenerationFailed;
        }
    }

    private void ShowError(string message)
    {
        _state.Status = GenerationStatusEnum.Failed;
        _state.ErrorMessage = message;
        _elapsed.Stop();
    }

    /// <summary>
    /// Stops the generation itself, not only the waiting: the job stays canceled and the page shows exactly the
    /// proposals it kept (spec "Cancel stops the generation", "Cancel keeps the flashcards that arrived").
    /// </summary>
    private async Task HandleCancelGeneration()
    {
        StopPolling();
        if (_jobId is { } jobId)
        {
            try
            {
                if (await GenerationService.CancelAsync(jobId) is { } status)
                {
                    await ApplyStatusAsync(status);
                }
            }
            catch (Exception ex)
            {
                await LogPageActionFailedAsync(ex, "CancelGeneration");
            }
        }

        if (_state.IsRunning)
        {
            _state.Status = GenerationStatusEnum.Canceled;
        }
        _elapsed.Stop();
    }

    private void StopPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
    }

    private Task HandleSourceChange(SourceInputModel model)
    {
        _state.Source = model;
        return Task.CompletedTask;
    }

    /// <summary>Back to the form with the same source text (spec "Try again", "Try again after a break-off").</summary>
    private async Task HandleRetry()
    {
        if (await ConfirmLossAsync(LossAction.Discard))
        {
            _state.ResetToForm();
        }
    }

    /// <summary>
    /// Asks in the single dialog before work would be lost, and answers at once when there is nothing to lose (spec
    /// "Confirmation before unsaved work is lost"; design D7). A newer question closes an open one as "Stay".
    /// </summary>
    private Task<bool> ConfirmLossAsync(LossAction action)
    {
        if (!_state.HasWorkToLose)
        {
            return Task.FromResult(true);
        }

        _pendingConfirmation?.Decision.TrySetResult(false);
        _pendingConfirmation = new PendingConfirmation(action,
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));
        StateHasChanged();
        return _pendingConfirmation.Decision.Task;
    }

    private void ResolveConfirmation(bool proceed)
    {
        var confirmation = _pendingConfirmation;
        _pendingConfirmation = null;
        confirmation?.Decision.TrySetResult(proceed);
    }

    /// <summary>
    /// Navigation inside the application, Logout included: "Stay" keeps the page as it is, "Leave page" stops a
    /// running generation and goes on.
    /// </summary>
    private async Task ConfirmLeaveAsync(LocationChangingContext context)
    {
        if (_leaving || !_state.HasWorkToLose)
        {
            return;
        }

        if (!await ConfirmLossAsync(LossAction.Leave))
        {
            context.PreventNavigation();
            return;
        }

        _leaving = true;

        if (_state.IsRunning)
        {
            await HandleCancelGeneration();
        }
    }

    private void HandleBulkAccept()
    {
        foreach (var proposal in _state.Proposals)
        {
            proposal.Selected = true;
        }
    }

    private void HandleToggleSelected(FlashcardProposalViewModel proposal) => proposal.Selected = !proposal.Selected;

    /// <summary>An unexpected failure of a page action, with the account id (change add-application-logging, D5).</summary>
    private async Task LogPageActionFailedAsync(Exception ex, string action) =>
        PageLog.PageActionFailed(Logger, ex, "Generate", action, await GetUserIdAsync());

    /// <summary>The current user's id from the NameIdentifier claim, or null when it cannot be read.</summary>
    private async Task<Guid?> GetUserIdAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        var userIdClaim = authState.User.FindFirst(ClaimTypes.NameIdentifier);
        return userIdClaim != null && Guid.TryParse(userIdClaim.Value, out var userId) ? userId : null;
    }

    /// <summary>
    /// Saves the selected proposals; afterwards the page returns to the form and says how many were saved (spec
    /// "Saving the selected proposals").
    /// </summary>
    private async Task HandleSaveSelected()
    {
        _state.IsSaving = true;
        _state.SaveError = null;
        try
        {
            var selected = _state.Proposals.Where(p => p.Selected).Select(p => p.ToDto()).ToList();
            var userId = await GetUserIdAsync();
            if (userId is null)
            {
                _state.SaveError = "Unable to determine current user. Please re-login.";
                return;
            }

            await GenerationService.SaveProposalsAsync(userId.Value, new SaveProposalsCommand { Proposals = selected });

            _state.ResetToForm();
            _state.SavedCount = selected.Count;
        }
        catch (Exception ex)
        {
            await LogPageActionFailedAsync(ex, "SaveProposals");
            _state.SaveError = $"Failed to save flashcards: {ex.Message}";
        }
        finally
        {
            _state.IsSaving = false;
        }
    }

    private void HandleProposalEdit(FlashcardProposalViewModel proposal) => _state.ActiveProposalId = proposal.Id;

    private void HandleCloseEditDialog() => _state.ActiveProposalId = null;

    /// <summary>Saving an edit changes the proposal and selects it (spec "Editing a proposal").</summary>
    private void HandleProposalSave(FlashcardProposalViewModel editedProposal)
    {
        var existingProposal = _state.Proposals.First(p => p.Id == editedProposal.Id);
        existingProposal.Front = editedProposal.Front;
        existingProposal.Back = editedProposal.Back;
        existingProposal.Example = editedProposal.Example;
        existingProposal.Notes = editedProposal.Notes;
        existingProposal.Selected = true;

        _state.ActiveProposalId = null;
    }

    /// <summary>Leaving the page stops a running generation, so its answer is not written and paid for in vain.</summary>
    public void Dispose()
    {
        _pendingConfirmation?.Decision.TrySetResult(false);
        StopPolling();
        if (_state.IsRunning && _jobId is { } jobId)
        {
            _ = GenerationService.CancelAsync(jobId);
        }
    }
}
