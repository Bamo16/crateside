using Crateside.Core.Ledger;

namespace Crateside.Core.Orchestration.Verdict;

/// <summary>What a recorded call of the user's did: the key it named, the confidence before and after, and whether there are stems to tag.</summary>
public sealed record KeyCallResult(
    string Key,
    bool Sure,
    KeyConfidence? Before,
    KeyConfidence After,
    bool HasStems
)
{
    /// <summary>The line after a pick.</summary>
    public string Picked => $"{Key}, {(Sure ? "sure" : "not sure")}, recorded.{Moved}{Tagged}";

    /// <summary>The line after only the sureness changed.</summary>
    public string Changed => $"{(Sure ? "Sure" : "Not sure")}, recorded.{Moved}{Tagged}";

    private string Moved =>
        Before is { } before and not KeyConfidence.Unknown && before != After
            ? $" Confidence {before.ToString().ToUpperInvariant()} → {After.ToString().ToUpperInvariant()}."
            : string.Empty;

    private string Tagged =>
        (Sure, HasStems) switch
        {
            (false, true) => $" The stems are tagged {Key} and in Key caveat.",
            (false, false) => $" The stems will be tagged {Key} and put in Key caveat.",
            (true, false) => $" The stems will be tagged {Key}.",
            _ => string.Empty,
        };
}
