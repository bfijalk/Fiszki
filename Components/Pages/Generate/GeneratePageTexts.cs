namespace Fiszki.Components.Pages.Generate;

/// <summary>
/// The numbers and texts the Generate page derives from a generation, kept out of the markup so they can be tested
/// (change refresh-generate-page-with-live-progress, design D5; spec ai-flashcard-generation).
/// </summary>
public static class GeneratePageTexts
{
    /// <summary>The error of a generation that failed (spec ai-generation-availability, "Failed generation shows an error").</summary>
    public const string GenerationFailed = "AI generation failed. Please try again.";

    /// <summary>"1 flashcard", "5 flashcards".</summary>
    public static string Flashcards(int count) => count == 1 ? "1 flashcard" : $"{count} flashcards";

    /// <summary>The card being written: one more than those that arrived, never more than the requested number.</summary>
    public static int WritingNumber(int arrived, int requested) => Math.Max(1, Math.Min(arrived + 1, requested));

    /// <summary>"Writing flashcard 3 of 5" (spec "Progress while generating").</summary>
    public static string Writing(int arrived, int requested) =>
        $"Writing flashcard {WritingNumber(arrived, requested)} of {requested}";

    /// <summary>The share of the requested flashcards that arrived, as a whole percentage from 0 to 100.</summary>
    public static int ProgressPercent(int arrived, int requested) =>
        requested <= 0 ? 0 : Math.Clamp((int)Math.Round(arrived * 100.0 / requested), 0, 100);

    /// <summary>The stage of a running generation: waiting for the AI's answer until the first card arrives.</summary>
    public static string Stage(int arrived) =>
        arrived == 0 ? "Waiting for the AI's answer" : "The AI is writing your flashcards";

    /// <summary>Elapsed time as minutes and seconds, "0:08".</summary>
    public static string Elapsed(TimeSpan elapsed) => $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";

    /// <summary>"Generation completed: 5 flashcards." and, when fewer arrived, how many were requested.</summary>
    public static string Completed(int arrived, int requested) =>
        arrived < requested
            ? $"Generation completed: {Flashcards(arrived)} ({requested} requested)."
            : $"Generation completed: {Flashcards(arrived)}.";

    /// <summary>"Generation canceled." and, when flashcards arrived, that they can still be saved.</summary>
    public static string Canceled(int arrived, int requested) =>
        arrived == 0
            ? "Generation canceled."
            : $"Generation canceled: {arrived} of {requested} flashcards arrived. You can still select and save them.";

    /// <summary>The warning of a generation that broke off (spec "Generation that breaks off keeps its flashcards").</summary>
    public static string BrokeOff(int arrived, int requested) =>
        $"AI stopped after {arrived} of {requested} flashcards. You can save these or try again.";

    /// <summary>"Saved 2 flashcards."</summary>
    public static string Saved(int count) => $"Saved {Flashcards(count)}.";
}
