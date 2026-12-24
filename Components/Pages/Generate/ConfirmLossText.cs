namespace Fiszki.Components.Pages.Generate;

/// <summary>What the user is about to do that would lose a running generation or selected proposals.</summary>
public enum LossAction
{
    /// <summary>Leaving the page within the application, Logout included.</summary>
    Leave,

    /// <summary>Starting a new generation or "Try Again", which remove the proposals on the page.</summary>
    Discard
}

/// <summary>
/// The text and the confirm button of the single confirmation dialog (spec ai-flashcard-generation, "Text of the
/// confirmation"; change refresh-generate-page-with-live-progress, design D7).
/// </summary>
public sealed record ConfirmLossText(string Message, string ConfirmLabel)
{
    public static ConfirmLossText For(LossAction action, bool running, int arrived, int requested, int selected)
    {
        var confirmLabel = action == LossAction.Leave ? "Leave page" : "Discard";

        if (running)
        {
            return new ConfirmLossText(
                arrived == 0
                    ? "Generation is still running. If you leave, it stops."
                    : $"Generation is still running ({arrived} of {requested} so far). If you leave, it stops and these flashcards will be lost.",
                confirmLabel);
        }

        var unsaved = selected == 1
            ? "You have 1 selected flashcard that is not saved."
            : $"You have {selected} selected flashcards that are not saved.";
        var verb = action == LossAction.Leave ? "leave" : "continue";
        var lost = selected == 1 ? "it will be lost." : "they will be lost.";
        return new ConfirmLossText($"{unsaved} If you {verb}, {lost}", confirmLabel);
    }
}
