using Microsoft.Playwright;

namespace Fiszki.FunctionalTests.Abstractions;

public interface INavigable
{
    Task NavigateAsync();
}

public interface IFormPage
{
    Task EnterEmailAsync(string email);
}

public interface ILoginPage : INavigable, IFormPage
{
    Task EnterPasswordAsync(string password);
    Task ClickLoginAsync();
    Task<bool> IsLoginButtonDisabledAsync();
}

public interface IRegisterPage : INavigable, IFormPage
{
    Task EnterPasswordAsync(string password);
    Task EnterConfirmPasswordAsync(string confirmPassword);
    ILocator PasswordMismatchMessage { get; }
}

public interface IFlashcardGenerationPage : INavigable
{
    Task EnterSourceTextAsync(string text);
    Task SetMaximumCardsAsync(int maxCards);
    Task ClickGenerateFlashcardsAsync();

    /// <summary>Clicks Generate Flashcards without waiting for the generation to end.</summary>
    Task StartGenerationAsync();

    /// <summary>Waits until the generation has ended: completed, canceled, broken off, failed or refused.</summary>
    Task WaitForGenerationEndAsync();

    Task ClickAcceptAllAsync();
    Task ClickSaveSelectedAsync();
}

public interface IFlashcardsPage : INavigable
{
    Task<bool> IsFlashcardVisibleAsync(string flashcardText);
    Task ClickFlashcardAsync(string flashcardText);
    Task<bool> IsLoadingAsync();
    Task<bool> HasFlashcardsAsync();
    Task<int> GetTotalFlashcardCountAsync();
    Task<int> GetAiGeneratedCountAsync();
    Task<int> GetManualCountAsync();
    Task ClickFilterAsync(string filterType); // "Total", "Ai", "Manual"
    Task ClearFilterAsync();
    Task ToggleViewModeAsync();
    Task<bool> IsCardViewActiveAsync();
    Task ClickGenerateMoreCardsAsync();
    Task ClickAddManualCardAsync();
    Task FlipCardAsync(string cardText);
    Task<bool> IsCardFlippedAsync(string cardText);
    Task EditCardAsync(string cardText);
    Task DeleteCardAsync(string cardText);
    Task ConfirmDeleteAsync();
    Task CancelDeleteAsync();
    
    // Delete functionality for FlashcardDeletion.feature
    Task ClickDeleteButtonForFirstFlashcardAsync();
    Task<bool> IsDeleteConfirmationModalVisibleAsync();
    Task ClickConfirmDeleteAsync();
    Task ClickCancelDeleteAsync();
    
    // Manual card creation methods
    Task EnterQuestionAsync(string question);
    Task EnterAnswerAsync(string answer);
    Task EnterTagsAsync(string tags);
    Task ClickCreateCardAsync();
    Task CancelCreateCardAsync();
    Task<bool> IsCreateModalVisibleAsync();
    /// <summary>Waits until the create dialog is shown; false when it is not within the element timeout.</summary>
    Task<bool> WaitForCreateModalVisibleAsync();
    /// <summary>Waits until the create dialog is gone; false when it is still shown after the element timeout.</summary>
    Task<bool> WaitForCreateModalHiddenAsync();
    Task<bool> IsDeleteModalVisibleAsync();
    Task<string?> GetCreateErrorAsync();

    // Archiving ("I learned it") for FlashcardArchiving.feature
    Task<bool> HasArchiveButtonAsync(string cardText);
    Task<bool> HasRestoreButtonAsync(string cardText);
    Task<bool> HasDeleteButtonAsync(string cardText);
    Task ClickArchiveCardAsync(string cardText);
    Task<bool> IsArchiveModalVisibleAsync();
    Task<string> GetArchiveModalTextAsync();
    Task ConfirmArchiveAsync();
    Task CancelArchiveAsync();
    Task RestoreCardAsync(string cardText);
    Task SwitchToArchivedViewAsync();
    Task SwitchToActiveViewAsync();
    Task<bool> IsViewEmptyMessageVisibleAsync();
    Task<int> GetLearningProgressAsync();
    Task<int> GetArchivedCountAsync();
    Task<bool> IsLearningProgressVisibleAsync();
}

public interface ILeaderboardPage : INavigable
{
    Task WaitUntilLoadedAsync();
    Task OpenByUrlAsync();
    Task<bool> WasRedirectedToLoginAsync();
    Task<bool> WaitForMenuItemAsync();
    Task<bool> IsMenuItemVisibleAsync();
    Task<bool> IsLeaderboardPageShownAsync();
    string CurrentUrl { get; }
    Task<IReadOnlyList<Fiszki.FunctionalTests.PageObjects.LeaderboardRowInfo>> GetRowsAsync();
    Task<Fiszki.FunctionalTests.PageObjects.LeaderboardBannerInfo> GetBannerAsync();
    Task<(int Page, int TotalPages)> GetPageIndicatorAsync();
    Task<bool> IsNextDisabledAsync();
    Task<bool> IsPreviousDisabledAsync();
    Task ClickNextAsync();
    Task ClickPreviousAsync();
    Task<string> GetVisibleTextAsync();
}
