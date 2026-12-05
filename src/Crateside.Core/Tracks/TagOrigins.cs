using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Ledger;

namespace Crateside.Core.Tracks;

/// <summary>The words the song page's Tags group uses to say where each value came from (#193).</summary>
public static class TagOrigins
{
    public const string NotLookedUp = "Not looked up yet";
    public const string Removed = "you removed it";

    public static string Word(GenreOrigin origin, string? artist = null) =>
        origin switch
        {
            GenreOrigin.LookedUp => "looked up",
            GenreOrigin.Learned => $"from your answers for {artist}",
            GenreOrigin.SetInLive => "set in Live",
            GenreOrigin.Removed => Removed,
            _ => "your call",
        };

    public static string Word(FamiliarityOrigin origin) =>
        origin switch
        {
            FamiliarityOrigin.LookedUp => "looked up",
            FamiliarityOrigin.SetInLive => "set in Live",
            _ => "your call",
        };

    /// <summary>A vocal answer's origin; one kept before origins were recorded reads as the person's call.</summary>
    public static string Word(AnswerOrigin? origin) =>
        origin is AnswerOrigin.Live ? "set in Live" : "your call";

    /// <summary>Whether no lookup has run for the song and nothing else gives it a genre.</summary>
    public static bool GenreNotLookedUp(GenreRecord? record) =>
        record is null or { Genres.Count: 0, LookedUpAt: null };

    /// <summary>Each genre the song has with the words for where it came from, in the order written.</summary>
    public static IReadOnlyList<(string Genre, string Origin)> GenreOrigins(GenreRecord record) =>
        [
            .. record.Genres.Select(genre =>
                (genre, Word(record.OriginOf(genre), record.LearnedFrom))
            ),
        ];

    /// <summary>
    /// The origin line for a song that has a genre: the origin once when all agree, else each genre
    /// with its own, as <c>Hip Hop looked up · Meme your call</c>.
    /// </summary>
    public static string GenreLine(GenreRecord record) =>
        GenreOrigins(record) is [(_, var first), ..] pairs
            ? pairs.All(pair => pair.Origin == first)
                ? first
                : string.Join(" · ", pairs.Select(pair => $"{pair.Genre} {pair.Origin}"))
            : GenreReason(record);

    /// <summary>Why a song has no genre: the second line under <c>No genre</c>.</summary>
    public static string GenreReason(GenreRecord? record) =>
        record switch
        {
            null or { LookedUpAt: null, Heard.Count: 0 } => NotLookedUp,
            { Heard.Count: 0, Rejected.Count: 0 } => "the sources know nothing of it",
            { Rejected.Count: > 0 } => Removed,
            _ => $"none of the 29 fits {string.Join(", ", record.Styles)}",
        };

    /// <summary>The Genre column's hover title and the strip's origin line in words, for any song.</summary>
    public static string GenreWords(GenreRecord? record) =>
        record is { Genres.Count: > 0 } ? GenreLine(record) : GenreReason(record);

    public static string FamiliarityWords(FamiliarityRecord? record) =>
        record switch
        {
            { Origin: { } origin } => Word(origin),
            { LookedUpAt: not null } => Removed,
            _ => NotLookedUp,
        };
}
