using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Ledger;
using Crateside.Core.Lrclib;
using Crateside.Core.Marks;
using Crateside.Core.MusicBrainz;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Playlist;

namespace Crateside.Core.Tracks;

public sealed class TrackAnnotationReader(
    ResolvedNameStore names,
    WorkingSet workingSet,
    DeletionLog deletions,
    GenreStore genres,
    FamiliarityStore familiarity,
    TrackMarkStore marks,
    IntakeStore? intake = null,
    MeasuringExclusionStore? exclusions = null,
    LrclibStore? lrclib = null,
    ReleaseFillStore? fills = null,
    TrackYearStore? years = null
)
{
    /// <summary>Everything recorded about the tracks, as if what was kept under a judged upload had moved to its song; reading saves nothing.</summary>
    public TrackAnnotations Read(KeyLedger ledger) =>
        new()
        {
            ResolvedNames = names.Read(),
            Acquisitions = workingSet.Acquisitions(),
            Deletions = deletions.All(),
            Genres = genres.ReadFollowed(ledger.SongFor),
            Familiarity = familiarity.ReadFollowed(ledger.SongFor),
            Marks = marks.ReadFollowed(ledger.SongFor),
            Releases =
                intake
                    ?.Read()
                    .Where(record => record.Release is not null)
                    .ToDictionary(record => record.TrackKey, record => record.Release!)
                ?? [],
            ReleaseFills = fills?.Read() ?? new Dictionary<string, ReleaseFill>(),
            TrackYears = years?.Read() ?? new Dictionary<string, TrackYears>(),
            TagNames =
                intake
                    ?.Read()
                    .Where(record => record.Release is not null)
                    .ToDictionary(
                        record => record.TrackKey,
                        record => new TagNames(record.Artist, record.SongTitle)
                    )
                ?? [],
            LrclibInstrumental =
                lrclib
                    ?.Read()
                    .Values.Where(record => record.ChangedPlan)
                    .Select(record => record.TrackKey)
                    .ToHashSet(StringComparer.Ordinal)
                ?? [],
        };

    /// <summary>
    /// Moves every genre, familiarity, mark and measuring-exclusion record kept under a video ID onto the song the
    /// ledger has since judged it as; returns how many moved (ADR 0071).
    /// </summary>
    public int FollowSongs(KeyLedger ledger) =>
        genres.FollowSongs(ledger.SongFor)
        + familiarity.FollowSongs(ledger.SongFor)
        + marks.FollowSongs(ledger.SongFor)
        + (exclusions?.FollowSongs(ledger.SongFor) ?? 0);
}
