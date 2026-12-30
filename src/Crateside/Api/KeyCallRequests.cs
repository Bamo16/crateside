using Crateside.Core.Ledger;

namespace Crateside.Api;

public sealed record KeyCallRequest
{
    /// <summary>Who is asking, as free text: <c>agent: coordination</c>, <c>maintainer</c>.</summary>
    public string? RequestedBy { get; init; }

    /// <summary>The key, such as <c>G minor</c> or <c>Bb major</c>.</summary>
    public string? Key { get; init; }

    /// <summary>A mode other than major or minor, such as <c>Dorian</c>; the key is then its tag.</summary>
    public string? Mode { get; init; }

    /// <summary>Whether the user is sure of it; true when left out.</summary>
    public bool? Sure { get; init; }
}

public sealed record SurenessRequest
{
    /// <summary>Who is asking, as free text.</summary>
    public string? RequestedBy { get; init; }

    public bool? Sure { get; init; }
}

public sealed record KeyCallView
{
    public required string VideoId { get; init; }

    public required string Key { get; init; }

    public required bool Sure { get; init; }

    public KeyConfidence? ConfidenceBefore { get; init; }

    public required KeyConfidence Confidence { get; init; }

    public required string RequestedBy { get; init; }
}
