namespace Fiszki.Services.Exceptions;

/// <summary>
/// The AI's answer ended because it reached its token limit, before it was complete (change
/// refresh-generate-page-with-live-progress, design D3). The cards completed before the limit were already returned;
/// the generation breaks off with them (spec ai-flashcard-generation, "Generation that breaks off keeps its
/// flashcards").
/// </summary>
public class AiAnswerCutShortException : Exception
{
    /// <summary>The number of complete cards the answer held before it was cut short.</summary>
    public int CardCount { get; }

    public AiAnswerCutShortException(int cardCount)
        : base($"The AI's answer reached its token limit after {cardCount} complete flashcards.")
    {
        CardCount = cardCount;
    }
}
