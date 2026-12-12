using AbleKit.Analysis;
using Crateside.Core.KeyDetection;
using Crateside.Core.Merging;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Orchestration.Edits;

/// <summary>The files a merge is built from.</summary>
public sealed record MergeInputs(string Source, string Vocal, string Instrumental)
{
    /// <summary>Beside the instrumental, named as it is with the merge's label.</summary>
    public string Target =>
        Path.Combine(
            Path.GetDirectoryName(Instrumental)!,
            Path.GetFileName(Instrumental)
                .Replace(
                    $"({InstrumentalMerging.FromLabel})",
                    $"({InstrumentalMerging.Label})",
                    StringComparison.OrdinalIgnoreCase
                )
        );
}

/// <summary>One stretch as the review shows it.</summary>
/// <param name="Bars">The bars it spans on the instrumental's warp, <c>6–8</c>; null when the instrumental is not warped.</param>
public sealed record MergeStretchView(
    double Start,
    double End,
    string? Bars,
    double? NullDb,
    double? WorstDb,
    bool Flagged
);

/// <summary>What a merge would do, read before it is written (ADR 0125).</summary>
public sealed record MergeReview
{
    public MergeOutcome? Outcome { get; init; }

    /// <summary>Why nothing could be planned: a missing file, a failed decode.</summary>
    public string? Problem { get; init; }

    /// <summary>How far the source is lowered to meet the instrumental.</summary>
    public double? GainDb { get; init; }

    public IReadOnlyList<MergeStretchView> Stretches { get; init; } = [];

    /// <summary>A merged file is there already, so writing replaces it.</summary>
    public bool Replaces { get; init; }

    public string? Target { get; init; }

    public IReadOnlyList<MergeStretchView> Flagged => [.. Stretches.Where(s => s.Flagged)];
}

/// <summary>What writing a merge did, or why it did not.</summary>
public abstract record MergeApplied
{
    private MergeApplied() { }

    /// <param name="Warp">What became of its warp, as a phrase.</param>
    public sealed record Written(string Path, string Warp) : MergeApplied;

    /// <param name="NeedsConfirm">A merged file is there, and writing would replace it.</param>
    public sealed record Refused(string Why, bool NeedsConfirm = false) : MergeApplied;
}

/// <summary>
/// Builds a track's merged instrumental beside its <c>Instrumental - Full</c> and adopts it, after the
/// maintainer has chosen for every flagged stretch (ADR 0125). Shaped like <see cref="SampleAdoption"/>.
/// </summary>
public sealed class InstrumentalMerging(
    SourceIndex sources,
    CratesidePaths paths,
    IProcessRunner runner,
    TrackInstructionStore instructions,
    SidecarWriter writer,
    MergePreviews previews,
    ActionLog actions,
    TimeProvider time
)
{
    public const string Label = "Instrumental - Merged";
    public const string FromLabel = "Instrumental - Full";
    public const string VocalLabel = "Vocal - Full";
    private const int Channels = 2;
    private const string Ffmpeg = "ffmpeg";

    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>The source, <c>Vocal - Full</c> and <c>Instrumental - Full</c> of one upload, when all three are on disk.</summary>
    public MergeInputs? InputsOf(TrackRow row)
    {
        var stems = row.Samples.Where(sample => sample.Kind is StemKind.Preset).ToList();

        foreach (var instrumental in stems.Where(sample => IsLabel(sample, FromLabel)))
        {
            var upload = instrumental.SourceTrackKey ?? row.TrackKey;

            if (
                Resolve(instrumental.Path) is { } instrumentalPath
                && stems.FirstOrDefault(sample =>
                    IsLabel(sample, VocalLabel)
                    && (sample.SourceTrackKey ?? row.TrackKey) == upload
                    && Resolve(sample.Path) is not null
                )
                    is { } vocal
                && sources.PathOf(upload) is { } source
            )
                return new MergeInputs(source, Resolve(vocal.Path)!, instrumentalPath);
        }

        return null;
    }

    /// <summary>Plans the merge and writes its previews for the player.</summary>
    public async Task<MergeReview> PlanAsync(TrackRow row, CancellationToken ct = default)
    {
        if (InputsOf(row) is not { } inputs)
            return new MergeReview { Problem = NoInputs };

        await _one.WaitAsync(ct);

        try
        {
            var (audio, error) = await DecodeAsync(inputs, ct);

            if (audio is null)
                return new MergeReview { Problem = error };

            var plan = PlanOf(audio);

            if (plan.Outcome is MergeOutcome.Ready)
                await WritePreviewsAsync(row.TrackKey, audio, plan, ct);
            else
                previews.Clear(row.TrackKey);

            return new MergeReview
            {
                Outcome = plan.Outcome,
                GainDb = plan.Outcome is MergeOutcome.DoesNotLineUp ? null : plan.GainDb,
                Stretches = Views(plan, inputs.Instrumental),
                Replaces = File.Exists(inputs.Target),
                Target = inputs.Target,
            };
        }
        finally
        {
            _one.Release();
        }
    }

    /// <summary>Builds and writes the merge with these choices, adopts it and gives it the instrumental's warp.</summary>
    public async Task<MergeApplied> ApplyAsync(
        TrackRow row,
        IReadOnlyList<MergeChoice> choices,
        bool replace,
        string? by = null,
        CancellationToken ct = default
    )
    {
        if (InputsOf(row) is not { } inputs)
            return new MergeApplied.Refused(NoInputs);

        if (File.Exists(inputs.Target) && !replace)
            return new MergeApplied.Refused(
                $"{Path.GetFileName(inputs.Target)} is there already; confirm to replace it.",
                NeedsConfirm: true
            );

        await _one.WaitAsync(ct);

        try
        {
            var (audio, error) = await DecodeAsync(inputs, ct);

            if (audio is null)
                return new MergeApplied.Refused(error!);

            var plan = PlanOf(audio);

            if (plan.Outcome is not MergeOutcome.Ready)
                return new MergeApplied.Refused(Sentence(plan.Outcome));

            if (InstrumentalMerge.Taking(plan, choices) is not { } taking)
                return new MergeApplied.Refused(
                    "Choose source or instrumental for every flagged stretch first."
                );

            var merged = InstrumentalMerge.Build(
                audio.Source,
                audio.Instrumental,
                Channels,
                plan.Gain,
                taking.Select(stretch => stretch.Span)
            );
            var part = inputs.Target + ".part";

            if (
                await new MergeFile(runner, Ffmpeg).WriteAsync(merged, Channels, part, ct) is
                { } failed
            )
                return new MergeApplied.Refused($"The merge could not be written: {failed}");

            // Tagged before it lands, so no scan ever reads it without its provenance.
            try
            {
                Tag(part, inputs.Instrumental, row.TrackKey);
                RecycleBin.Remove(inputs.Target);
                RecycleBin.Remove(StemFileName.AnalysisFor(inputs.Target));
                File.Move(part, inputs.Target);
            }
            catch (Exception ex)
                when (ex
                        is IOException
                            or UnauthorizedAccessException
                            or TagLib.CorruptFileException
                )
            {
                File.Delete(part);

                return new MergeApplied.Refused(
                    $"The merge could not be put in place: {ex.Message}"
                );
            }

            if (
                !row.Plan.AdoptedSamples.Any(adopted =>
                    adopted.Label.Equals(Label, StringComparison.OrdinalIgnoreCase)
                )
            )
                instructions.SetPlan(
                    row.TrackKey,
                    row.Plan.Keeping(new AdoptedSample { Label = Label })
                );

            var warp = await writer.BorrowAsync(inputs.Target, [], [inputs.Instrumental], ct);

            actions.Record(
                row.TrackKey,
                UserActionKind.InstrumentalMerged,
                Path.GetFileName(inputs.Target),
                by: by
            );
            previews.Clear(row.TrackKey);

            return new MergeApplied.Written(inputs.Target, WarpPhrase(warp));
        }
        finally
        {
            _one.Release();
        }
    }

    /// <summary>What a plan that writes nothing means, in a sentence.</summary>
    public static string Sentence(MergeOutcome outcome) =>
        outcome switch
        {
            MergeOutcome.NothingToMerge =>
                "The vocal is never silent for 2 s or more, so the merge would be the instrumental.",
            MergeOutcome.NothingToRestore =>
                "In every vocal-silent stretch the instrumental already holds what the source does, so the merge would change nothing audible.",
            MergeOutcome.DoesNotLineUp =>
                "No vocal-silent stretch of the source matches the instrumental: the source on disk is not the one the stems were cut from.",
            _ => "Every flagged stretch needs a choice.",
        };

    private const string NoInputs =
        "A merge needs the track's source on disk, a Vocal - Full and an Instrumental - Full cut from it.";

    private sealed record Decoded(
        float[] Source,
        float[] Instrumental,
        float[] SourceMono,
        float[] InstrumentalMono,
        float[] VocalMono
    );

    private async Task<(Decoded? Audio, string? Error)> DecodeAsync(
        MergeInputs inputs,
        CancellationToken ct
    )
    {
        var decoder = new PcmDecoder(runner, Ffmpeg);
        var source = decoder.DecodeAsync(inputs.Source, null, ct, Channels);
        var instrumental = decoder.DecodeAsync(inputs.Instrumental, null, ct, Channels);
        var vocal = decoder.DecodeAsync(inputs.Vocal, null, ct, Channels);

        await Task.WhenAll(source, instrumental, vocal);

        if (
            (await source, await instrumental, await vocal)
            is not
            (
                DecodeOutcome.Decoded
                (var s),
                DecodeOutcome.Decoded
                (var i),
                DecodeOutcome.Decoded
                (var v)
            )
        )
            return (
                null,
                new[] { await source, await instrumental, await vocal }
                    .OfType<DecodeOutcome.Failed>()
                    .Select(failed => $"A file could not be decoded: {failed.Error}")
                    .First()
            );

        return (
            new Decoded(
                s,
                i,
                MergePlan.Mono(s, Channels),
                MergePlan.Mono(i, Channels),
                MergePlan.Mono(v, Channels)
            ),
            null
        );
    }

    private static MergePlan PlanOf(Decoded audio) =>
        MergePlan.Of(audio.SourceMono, audio.InstrumentalMono, audio.VocalMono);

    private async Task WritePreviewsAsync(
        string trackKey,
        Decoded audio,
        MergePlan plan,
        CancellationToken ct
    )
    {
        var file = new MergeFile(runner, Ffmpeg);
        var merge = InstrumentalMerge.Build(
            audio.Source,
            audio.Instrumental,
            Channels,
            plan.Gain,
            plan.Stretches.Select(stretch => stretch.Span)
        );

        await file.WriteAsync(merge, Channels, previews.Claim(trackKey, MergePreviews.MergeId), ct);
        await file.WriteAsync(
            InstrumentalMerge.WhatTheSourceAdds(audio.Source, audio.Instrumental, Channels, plan),
            Channels,
            previews.Claim(trackKey, MergePreviews.AddsId),
            ct
        );
        previews.Announce();
    }

    private static IReadOnlyList<MergeStretchView> Views(MergePlan plan, string instrumental)
    {
        Warp? warp =
            AnalysisFile.TryRead(StemFileName.AnalysisFor(instrumental), out var analysis)
            && analysis is { IsDefaultClipSaved: true, Warp.IsWarped: true }
                ? analysis.Warp
                : null;

        return
        [
            .. plan.Stretches.Select(stretch => new MergeStretchView(
                stretch.Start,
                stretch.End,
                warp is null ? null : Bars(warp, stretch.Span),
                stretch.NullDb is { } nulled ? Math.Round(nulled, 1) : null,
                stretch.WorstDb is { } worst ? Math.Round(worst, 1) : null,
                stretch.Flagged
            )),
        ];
    }

    private static string? Bars(Warp warp, SampleSpan span)
    {
        var ruler = BarRuler.Of(warp.TimeSignature);

        return
            (WarpEdit.BeatAt(warp, span.StartSeconds), WarpEdit.BeatAt(warp, span.EndSeconds))
                is ({ } from, { } to)
            ? $"{ruler.BarAt(from)}–{ruler.BarAt(to)}"
            : null;
    }

    private static string WarpPhrase(WarpOutcome warp) =>
        warp switch
        {
            WarpOutcome.Written => $"warp copied from {FromLabel}",
            WarpOutcome.NoWarpedSibling => $"waits for a warp: {FromLabel} has none saved",
            WarpOutcome.Failed(var error) => $"its warp was not written: {error}",
            _ => "its warp was not written",
        };

    /// <summary>The instrumental's title, artists, album and art, and the adoption comment (ADR 0022).</summary>
    private void Tag(string part, string instrumental, string trackKey)
    {
        using var source = TagLib.File.Create(instrumental);
        using var target = TagLib.File.Create(part, "taglib/flac", TagLib.ReadStyle.Average);

        target.Tag.Title = source.Tag.Title;
        target.Tag.Performers = source.Tag.Performers;
        target.Tag.AlbumArtists = source.Tag.AlbumArtists;
        target.Tag.Album = source.Tag.Album;
        target.Tag.Year = source.Tag.Year;
        target.Tag.Pictures = source.Tag.Pictures;
        target.Tag.Comment = StemAdoption.Comment(
            trackKey,
            Label,
            SampleType.Instrumental,
            DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime)
        );
        target.Save();
    }

    private static bool IsLabel(TrackSample sample, string label) =>
        sample.Label.Equals(label, StringComparison.OrdinalIgnoreCase);

    private string? Resolve(string path) =>
        File.Exists(path)
            ? path
            : new[] { paths.StagingFolder, paths.LibraryFolder }
                .Where(folder => folder is { Length: > 0 })
                .Select(folder => Path.Combine(folder, Path.GetFileName(path)))
                .FirstOrDefault(File.Exists);
}
