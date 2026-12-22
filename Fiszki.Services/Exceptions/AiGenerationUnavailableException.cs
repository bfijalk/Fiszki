using Fiszki.Services.Models.AiGeneration;

namespace Fiszki.Services.Exceptions;

/// <summary>
/// A generation was refused because AI generation is not available to the user (spec ai-generation-availability,
/// "Generation is not started without an available key").
/// </summary>
public class AiGenerationUnavailableException : Exception
{
    public AiAvailability Availability { get; }

    public AiGenerationUnavailableException(AiAvailability availability)
        : base($"AI generation is not available: {availability.State}.")
    {
        Availability = availability;
    }
}
