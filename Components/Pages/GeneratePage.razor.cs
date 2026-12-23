using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing; // For LocationChangingEventArgs
using Microsoft.AspNetCore.Components.Authorization; // added for AuthenticationStateProvider
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.Generation; // Generation models
using MudBlazor;
using Fiszki.Components.Pages;
using Fiszki.Components.Pages.Generate; // Support view models & helpers
using System.Security.Claims; // added for user id claim

namespace Fiszki.Components.Pages; // Reverted to match .razor generated namespace

public partial class GeneratePage : ComponentBase, IDisposable
{
    [Inject] private IGenerationService GenerationService { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthStateProvider { get; set; } = default!; // new
    [Inject] private IAiGenerationAvailability AiAvailability { get; set; } = default!;
    [Inject] private ILogger<GeneratePage> Logger { get; set; } = default!;
    
    private GenerateFlashcardsViewState _state = new();
    private CancellationTokenSource? _pollCts;

    /// <summary>Whether the user can generate with AI, and why not (spec ai-generation-availability).</summary>
    private AiAvailability? _availability;
    private bool _isCheckingAvailability = true;

    private bool AiUnavailable => _availability is { CanGenerate: false };
    
    protected override async Task OnInitializedAsync()
    {
        //NavigationManager.LocationChanging += OnLocationChanging;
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
    
    // private async void OnLocationChanging(object? sender,  LocationChangingEventArgs e)
    // {
    //     if (_isNavigating || !_state.HasUnsavedEdits)
    //     {
    //         return;
    //     }
    //
    //     e.PreventNavigation();
    //     
    //     var parameters = new DialogParameters();
    //     var dialog = await DialogService.ShowAsync<UnsavedChangesDialog>("Unsaved Changes", parameters);
    //     var result = await dialog.Result;
    //
    //     if (!result.Canceled)
    //     {
    //         _isNavigating = true;
    //         NavigationManager.NavigateTo(e.DestinationLocation);
    //     }
    // }
    //
    private async Task HandleGenerateSubmit()
    {
        try
        {
            _state.Status = GenerationStatusEnum.Queued;
            _state.ErrorMessage = null;
            
            var userId = await GetUserIdAsync();
            if (userId is null)
            {
                _state.Status = GenerationStatusEnum.Failed;
                _state.ErrorMessage = "Unable to determine current user. Please re-login.";
                return;
            }

            var command = new StartGenerationCommand
            {
                UserId = userId.Value,
                SourceText = _state.Source.Text,
                Language = _state.Source.Language,
                MaxCards = _state.Source.MaxCards
            };
            
            var job = await GenerationService.StartAsync(command);
            _pollCts = new CancellationTokenSource();
            
            await PollGenerationStatus(job.JobId, _pollCts.Token);
        }
        catch (AiGenerationUnavailableException ex)
        {
            // The key became unusable since the page was opened: show why instead of starting (spec "Generation is
            // not started without an available key").
            _availability = ex.Availability;
            _state.Status = GenerationStatusEnum.Idle;
            _state.ErrorMessage = null;
        }
        catch (FluentValidation.ValidationException ex)
        {
            // Expected: the service has logged the refused generation (change add-application-logging, design D5).
            _state.Status = GenerationStatusEnum.Failed;
            _state.ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            await LogPageActionFailedAsync(ex, "StartGeneration");
            _state.Status = GenerationStatusEnum.Failed;
            _state.ErrorMessage = ex.Message;
        }
    }
    
    private async Task PollGenerationStatus(Guid jobId, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var status = await GenerationService.GetStatusAsync(jobId, ct);
                
                _state.Status = status.Status;
                if (status.Proposals != null)
                {
                    _state.Proposals = status.Proposals.Select(FlashcardProposalViewModel.FromDto).ToList();
                }
                
                if (status.Status == GenerationStatusEnum.Failed)
                {
                    await ShowFailureAsync(status);
                    break;
                }

                if (status.Status == GenerationStatusEnum.Completed)
                {
                    break;
                }
                
                await Task.Delay(1500, ct);
            }
        }
        catch when (ct.IsCancellationRequested)
        {
            _state.Status = GenerationStatusEnum.Canceled;
        }
        catch (Exception ex)
        {
            await LogPageActionFailedAsync(ex, "PollGeneration");
            _state.Status = GenerationStatusEnum.Failed;
            _state.ErrorMessage = ex.Message;
        }
    }
    
    /// <summary>
    /// A rejected key or missing credits turn the page into the unavailable notice; any other failure shows the
    /// job's error with Try Again (spec "Failed generation shows an error"; design D5).
    /// </summary>
    private async Task ShowFailureAsync(GenerationStatusDto status)
    {
        _state.Proposals.Clear();
        if (status.FailureKind is GenerationFailureKind.KeyRejected or GenerationFailureKind.NoCredits)
        {
            await RefreshAvailabilityAsync();
            if (AiUnavailable)
            {
                _state.Status = GenerationStatusEnum.Idle;
                _state.ErrorMessage = null;
                return;
            }
        }

        _state.ErrorMessage = status.Error ?? "AI generation failed. Please try again.";
    }

    private SelectionStats GetSelectionStats() => new(
        _state.Proposals.Count,
        _state.Proposals.Count(p => p.Selected),
        _state.Proposals.Count(p => p.Accepted),
        _state.Proposals.Count(p => p.Rejected),
        _state.Proposals.Count(p => !p.Rejected)
    );
        
    private Task HandleSourceChange(SourceInputModel model)
    {
        _state.Source = model;
        return Task.CompletedTask;
    }
    
    private void HandleCancelGeneration()
    {
        _pollCts?.Cancel();
        _state.Status = GenerationStatusEnum.Canceled;
    }

    private void HandleRetry()
    {
        _state.Status = GenerationStatusEnum.Idle;
        _state.ErrorMessage = null;
        _state.Proposals.Clear();
    }

    private void HandleBulkAccept()
    {
        foreach (var proposal in _state.Proposals.Where(p => !p.Rejected))
        {
            proposal.Selected = true;
            proposal.Accepted = true;
        }
    }

    private void HandleBulkReject()
    {
        foreach (var proposal in _state.Proposals.Where(p => !p.Rejected))
        {
            proposal.Selected = false;
            proposal.Rejected = true;
        }
    }

    /// <summary>The current user's id from the NameIdentifier claim, or null when it cannot be read.</summary>
    /// <summary>An unexpected failure of a page action, with the account id (change add-application-logging, D5).</summary>
    private async Task LogPageActionFailedAsync(Exception ex, string action) =>
        PageLog.PageActionFailed(Logger, ex, "Generate", action, await GetUserIdAsync());

    private async Task<Guid?> GetUserIdAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        var userIdClaim = authState.User.FindFirst(ClaimTypes.NameIdentifier);
        return userIdClaim != null && Guid.TryParse(userIdClaim.Value, out var userId) ? userId : null;
    }

    private async Task HandleSaveSelected()
    {
        try
        {
            _state.IsSaving = true;
            var selectedProposals = _state.Proposals
                .Where(p => p.Selected && !p.Rejected)
                .Select(p => p.ToDto())
                .ToList();

            var authState = await AuthStateProvider.GetAuthenticationStateAsync();
            var userIdClaim = authState.User.FindFirst(ClaimTypes.NameIdentifier);
            if (userIdClaim == null || !Guid.TryParse(userIdClaim.Value, out var userId))
            {
                await DialogService.ShowMessageBox(
                    "Error",
                    "Unable to determine current user. Please re-login.",
                    yesText: "OK");
                return;
            }

            var command = new SaveProposalsCommand { Proposals = selectedProposals };
            await GenerationService.SaveProposalsAsync(userId, command); // pass real user id

            _state.Proposals.Clear();
            _state.Status = GenerationStatusEnum.Idle;
            
            await DialogService.ShowMessageBox(
                "Success",
                "Selected flashcards have been saved successfully.",
                yesText: "OK");
        }
        catch (Exception ex)
        {
            await LogPageActionFailedAsync(ex, "SaveProposals");
            await DialogService.ShowMessageBox(
                "Error",
                $"Failed to save flashcards: {ex.Message}",
                yesText: "OK");
        }
        finally
        {
            _state.IsSaving = false;
        }
    }

    private Task HandleProposalEdit(FlashcardProposalViewModel proposal)
    {
        _state.ActiveProposalId = proposal.Id;
        StateHasChanged();
        return Task.CompletedTask;
    }

    private void HandleCloseEditDialog()
    {
        _state.ActiveProposalId = null;
    }

    private void HandleProposalSave(FlashcardProposalViewModel editedProposal)
    {
        var existingProposal = _state.Proposals.First(p => p.Id == editedProposal.Id);
        existingProposal.Front = editedProposal.Front;
        existingProposal.Back = editedProposal.Back;
        existingProposal.Example = editedProposal.Example;
        existingProposal.Notes = editedProposal.Notes;
        existingProposal.Selected = true;
        existingProposal.Accepted = true;
        existingProposal.Rejected = false;
        
        _state.ActiveProposalId = null;
    }
    
    public void Dispose()
    {
        //NavigationManager.LocationChanging -= OnLocationChanging;
        _pollCts?.Cancel();
        _pollCts?.Dispose();
    }
}
