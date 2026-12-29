using System.Text.Json.Serialization;

namespace Crateside.Core.Ledger;

/// <summary>One recorded verdict for a song, or a restatement carrying one over to another upload.</summary>
public sealed record LedgerRun
{
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>The stored run's row; a restatement carries the run it restates.</summary>
    [JsonIgnore]
    public long RunId { get; init; }

    /// <summary>
    /// The song identity — normalized <c>artist - title</c>, lowercased, stem suffix
    /// stripped. What a supersede is filed under.
    /// </summary>
    public required string Song { get; init; }

    public string? Artist { get; init; }
    public string? Title { get; init; }

    /// <summary>
    /// What to call this song on screen — not <see cref="Song"/>, which is a lowercase slug.
    /// Falls back to the identity when a run recorded neither artist nor title.
    /// </summary>
    public string DisplayName =>
        this is { Artist: { Length: > 0 } artist, Title: { Length: > 0 } title }
            ? $"{artist} - {title}"
            : Song;

    /// <summary>Usually a YouTube Music URL. Null for runs recorded from a local file.</summary>
    public string? SourceUrl
    {
        get;
        init
        {
            field = value;
            SourceTrackKey = TrackKeys.TryParse(value, out var trackKey) ? trackKey : null;
        }
    }

    /// <summary>
    /// The work key from <see cref="SourceUrl"/> — the join onto a stem on disk.
    /// </summary>
    [JsonPropertyName("sourceVideoId")]
    public string? SourceTrackKey { get; private init; }

    /// <summary>The upload a restated verdict was judged from, while <see cref="SourceUrl"/> names the one now in use.</summary>
    public string? JudgedOnUrl
    {
        get;
        init
        {
            field = value;
            JudgedOnTrackKey = TrackKeys.TryParse(value, out var trackKey) ? trackKey : null;
        }
    }

    [JsonPropertyName("judgedOnVideoId")]
    public string? JudgedOnTrackKey { get; private init; }

    /// <summary>The verdict's primary tonal center, or null when withheld.</summary>
    public TonalCenter? Center { get; init; }

    public bool Mixed { get; init; }

    public IReadOnlyList<Section> Sections { get; init; } = [];

    /// <summary>The tagged key in ASCII spelling (<c>G# major</c>): the collapse of <see cref="Center"/>.</summary>
    public string? Key => Center?.Collapsed;

    public DiatonicMode? Mode => Center?.Mode;

    /// <summary>True when the tagged key loses the mode: the track is modal, and <see cref="Key"/> keeps only its tonic.</summary>
    public bool IsCollapsed => Center is { IsModal: true };

    /// <summary>The key as the song actually plays it (<c>D Dorian</c>), when it is modal.</summary>
    public string? ModalKey => Center is { IsModal: true, Name: var name } ? name : null;

    /// <summary>The confidence calculated from <see cref="Basis"/> when the ledger was read (ADR 0119).</summary>
    public KeyConfidence Confidence { get; init; }

    /// <summary>What the decider wrote; history, and nothing acts on it. Unknown where the judge wrote none.</summary>
    public KeyConfidence RecordedConfidence { get; init; }

    public VerdictBasis? Basis { get; init; }

    public DecidedBy DecidedBy { get; init; } = DecidedBy.Judge;

    /// <summary>The old BPM estimate, a warp starting point. Never written by a new run.</summary>
    public double? Bpm { get; init; }

    /// <summary>When this is a restatement: the time of the run whose verdict it carries over.</summary>
    public DateTimeOffset? Restates { get; init; }

    /// <summary>The user chose this key without being sure: recorded as `Unknown`, graded by the rest of the basis (ADR 0127).</summary>
    public bool NotSure =>
        DecidedBy is DecidedBy.Person
        && RecordedConfidence is KeyConfidence.Unknown
        && Center is not null;

    /// <summary>
    /// Whether this run produced a key the user would actually tag with: a call of the user's, sure
    /// or not, or a HIGH or MEDIUM. A LOW verdict may carry candidates, but is no answer (ADR 0127).
    /// </summary>
    public bool HasTaggableKey =>
        Key is not null
        && (
            DecidedBy is DecidedBy.Person
            || Confidence is KeyConfidence.High or KeyConfidence.Medium
        );

    internal static KeyConfidence ParseConfidence(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "HIGH" => KeyConfidence.High,
            "MEDIUM" => KeyConfidence.Medium,
            "LOW" => KeyConfidence.Low,
            "WITHHELD" => KeyConfidence.Withheld,
            _ => KeyConfidence.Unknown,
        };
}

/// <summary>How much the judge trusts its own verdict.</summary>
public enum KeyConfidence
{
    /// <summary>A confidence crateside does not know. Treated as no key, and never stored.</summary>
    Unknown,

    /// <summary>No single safe tag was given; <see cref="LedgerRun.Key"/> is null.</summary>
    Withheld,
    Low,
    Medium,
    High,
}
