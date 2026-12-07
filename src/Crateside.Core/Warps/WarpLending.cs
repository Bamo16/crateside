using System.Text.Json.Serialization;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Tempo;
using Microsoft.Extensions.Options;

namespace Crateside.Core.Warps;

/// <summary>
/// Gives every staged stem without a finished warp the warp its siblings agree on, whether the
/// stem just landed or the user just saved a sibling (#54, ADR 0043), or an auto warp at the
/// measured tempo when nothing of its upload is warped (#77, ADR 0047, ADR 0048), else a clip with
/// Warp off so it still arrives at its gain and color (ADR 0059).
/// </summary>
/// <param name="waiting">Stems left for Live to analyze, which nothing is written to meanwhile (#97).</param>
public sealed class WarpLending(
    CratesidePaths paths,
    SidecarWriter writer,
    IOptions<WarpOptions> options,
    IAutoWarpGrids? autoWarpGrids = null,
    LiveAnalyses? waiting = null,
    StageNotes? notes = null
)
{
    private readonly WarpOptions _options = options.Value;

    private readonly Dictionary<string, string> _tried = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Tries each staged stem whose own files or siblings' sidecars changed since its last try.</summary>
    public async Task<IReadOnlyList<WarpLoan>> LendAsync(CancellationToken ct = default)
    {
        var siblings = WarpSiblings.Scan([paths.StagingFolder, paths.LibraryFolder]);
        List<WarpLoan> loans = [];

        foreach (var target in siblings.In(paths.StagingFolder))
        {
            ct.ThrowIfCancellationRequested();

            if (waiting?.Of(target.Path) is not null)
                continue;

            var authorities = siblings.AuthoritiesFor(target);
            var sameKind = siblings.SameKindAs(target);
            IReadOnlyList<string> lenders =
            [
                .. authorities.Union(sameKind, StringComparer.OrdinalIgnoreCase),
            ];
            var tempo = _options.AutoWarps is not AutoWarps.Off
                ? TempoOf(siblings.CutsOf(target))
                : null;
            var grid = tempo?.Grid;
            var signature = Signature(target.Path, lenders, grid);

            if (_tried.TryGetValue(target.Path, out var tried) && tried == signature)
                continue;

            var outcome = await OutcomeAsync(
                target.Path,
                authorities,
                sameKind,
                tempo,
                siblings.CutsOf(target),
                ct
            );

            // A failure is a locked or half-written file, so it is tried again next time.
            if (outcome is WarpOutcome.Failed)
                _tried.Remove(target.Path);
            else
                _tried[target.Path] = Signature(target.Path, lenders, grid);

            if (outcome is not null)
            {
                var loan = new WarpLoan(target.Path, outcome, target.SourceTrackKey);
                loans.Add(loan);

                if (WarpSummary.Of(loan) is { } summary)
                    notes?.Record(loan.TrackKey, "Warp", summary);
            }
        }

        return loans;
    }

    /// <summary>The group's grid and the stem it was read from, which also times every stem's marker.</summary>
    private (AutoWarpGrid Grid, string From)? TempoOf(IEnumerable<SiblingFile> cuts) =>
        WarpSiblings
            .TempoSources(cuts)
            .Select(cut => (Grid: autoWarpGrids?.Of(cut), From: cut.Path))
            .FirstOrDefault(source => source.Grid is not null)
            is { Grid: { } grid } source
            ? (grid, source.From)
            : null;

    private string WhyNoTempo(IEnumerable<SiblingFile> cuts) =>
        WarpSiblings.TempoSources(cuts).FirstOrDefault() is { } source
            ? autoWarpGrids?.WhyNone(source) ?? AutoWarpGrid.WhyNone(null)
            : "no instrumental, kept source or karaoke stem to read a tempo from";

    /// <summary>A lent warp when a sibling holds one, else an auto warp, else Warp off; null when what applies is switched off.</summary>
    private async Task<WarpOutcome?> OutcomeAsync(
        string target,
        IReadOnlyList<string> authorities,
        IReadOnlyList<string> sameKind,
        (AutoWarpGrid Grid, string From)? tempo,
        IEnumerable<SiblingFile> cuts,
        CancellationToken ct
    )
    {
        if (writer.HasWarpToLend(authorities, sameKind))
            return _options.LendAutomatically
                ? await writer.BorrowAsync(target, authorities, sameKind, ct)
                : null;

        return (_options.AutoWarps, tempo) switch
        {
            (AutoWarps.Off, _) => null,
            (_, var (grid, from)) => await writer.StartAsync(target, sameKind, grid, from, ct),
            _ => await writer.UnwarpAsync(target, sameKind, ct, because: WhyNoTempo(cuts)),
        };
    }

    private static string Signature(
        string target,
        IReadOnlyList<string> lenders,
        AutoWarpGrid? grid
    ) =>
        string.Join(
            '|',
            [
                Stamp(target),
                Stamp($"{target}.asd"),
                .. lenders.Select(path => Stamp($"{path}.asd")),
                $"{grid}",
            ]
        );

    private static string Stamp(string path) =>
        new FileInfo(path) is { Exists: true } file
            ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}"
            : "-";
}

public sealed record WarpLoan(
    string Target,
    WarpOutcome Outcome,
    [property: JsonPropertyName("videoId")] string TrackKey
);

/// <summary>The <c>Warps</c> section of appsettings.</summary>
public sealed class WarpOptions
{
    public const string SectionName = "Warps";

    /// <summary>
    /// Whether staged stems take their siblings' finished warps without being asked. Off until the
    /// user has checked a borrowed warp in Live (ADR 0044).
    /// </summary>
    public bool LendAutomatically { get; set; }

    /// <summary>
    /// What stems of an upload nothing is warped on get (ADR 0047, ADR 0048, ADR 0054). Changed from
    /// Settings while crateside runs, so every reader looks again each time.
    /// </summary>
    public AutoWarps AutoWarps { get; set; } = AutoWarps.OnTheGrid;

    /// <summary>
    /// Whether the song page flags a default clip whose start is off a bar line, and the Tracks page
    /// offers the filter for it (#177). Changed from Settings while crateside runs.
    /// </summary>
    public bool FlagClipOffBarLine { get; set; } = true;

    /// <summary>The floor a steady reading's tempo is doubled up to (#265, ADR 0123); changed from Settings while crateside runs.</summary>
    public int TempoFloor { get; set; } = TempoFold.DefaultFloor;

    public int TempoCeiling { get; set; } = TempoFold.DefaultCeiling;

    public TempoFold Fold =>
        TempoFold.Refusal(TempoFloor, TempoCeiling) is null
            ? new(TempoFloor, TempoCeiling)
            : TempoFold.Default;
}

/// <summary>What crateside writes for a stem nothing of its upload is warped on.</summary>
public enum AutoWarps
{
    /// <summary>Nothing: the sidecar is left for Live to write, with Live's own transients.</summary>
    Off,

    /// <summary>The marker on a beat the transients place, and the clip starting on it (ADR 0054).</summary>
    OnTheGrid,
}
