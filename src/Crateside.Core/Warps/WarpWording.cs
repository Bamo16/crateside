using System.Globalization;
using Crateside.Core.Samples;
using Crateside.Core.Tempo;
using Humanizer;

namespace Crateside.Core.Warps;

/// <summary>How the warp view words a stem's warp: its chip, its lines, and whether each control applies (handoff 14).</summary>
/// <param name="nameOf">A stem's short name, as the sample list calls it.</param>
public sealed class WarpWording(WarpGroup group, Func<string, string> nameOf)
{
    public static string Time(double seconds)
    {
        var hundredths = (long)Math.Round(Math.Abs(seconds) * 100, MidpointRounding.AwayFromZero);
        var sign = seconds < 0 && hundredths > 0 ? "-" : string.Empty;

        return $"{sign}{hundredths / 6000}:{hundredths % 6000 / 100:00}.{hundredths % 100:00}";
    }

    public static string Day(DateTime when) => when.ToString("d MMM", CultureInfo.CurrentCulture);

    /// <summary>A signed offset as Live's status bar writes a duration, minutes:seconds:milliseconds: <c>+0:00:441</c>.</summary>
    public static string Offset(double milliseconds)
    {
        var whole = (long)Math.Round(Math.Abs(milliseconds), MidpointRounding.AwayFromZero);
        var sign =
            whole is 0 ? string.Empty
            : milliseconds < 0 ? "-"
            : "+";

        return $"{sign}{whole / 60_000}:{whole % 60_000 / 1000:00}:{whole % 1000:000}";
    }

    private static string ClipStartMoved(WrittenShift shift) =>
        shift is { ClipStartWasBar: { } was, ClipStartNowBar: { } now }
            ? $" The clip start moved from bar {was} to bar {now}, the first this file holds."
            : string.Empty;

    /// <summary>A tempo between markers, which is exact as a warp's figure is.</summary>
    public static string Tempo(double bpm) => TempoFormat.Format(TrackTempo.Typed(bpm)).Text;

    public static string Mode(AbleKit.Analysis.WarpMode mode) =>
        mode switch
        {
            AbleKit.Analysis.WarpMode.RePitch => "Re-Pitch",
            AbleKit.Analysis.WarpMode.ComplexPro => "Complex Pro",
            AbleKit.Analysis.WarpMode.Rex => "REX",
            _ => mode.ToString(),
        };

    /// <summary>Why an auto warp's marker got its beat, in one line, its beats numbered from 1 as Live's ruler numbers them (#176).</summary>
    public static string AutoWarpWhy(WrittenAutoWarp autoWarp)
    {
        var bar = autoWarp switch
        {
            { BarFrom: AutoWarpBar.Downbeat, Downbeat.Confidence: { } sure } =>
                $"beatdetect's downbeat, confidence {Hundredths(sure)}",
            { BarFrom: AutoWarpBar.Downbeat } => "beatdetect's downbeat",
            { BarFrom: AutoWarpBar.UnsureDownbeat, Downbeat.Confidence: { } unsure } =>
                $"downbeat confidence {Hundredths(unsure)} under {autoWarp.DownbeatSureAt.ToString("0.0#", CultureInfo.InvariantCulture)}, so beat 1{ReadSaid(autoWarp)}",
            { BarFrom: AutoWarpBar.UnsureDownbeat } =>
                $"no downbeat confidence, so beat 1{ReadSaid(autoWarp)}",
            { BarFrom: AutoWarpBar.NotInFours, Downbeat.BeatsPerBar: { } beats } =>
                $"beatdetect counted {beats} beats to the bar, so beat 1",
            { BarFrom: AutoWarpBar.NotInFours } => "beatdetect's bars are not of four, so beat 1",
            _ => "beatdetect read no downbeat, so beat 1",
        };
        var beat =
            autoWarp.BeatFrom is AutoWarpBeat.FoldAlone
                ? "; beatdetect gave no beat, so the transients alone placed it"
                : string.Empty;

        var offBeat = autoWarp is { Fold.Doubled: false, BarFrom: not AutoWarpBar.Downbeat }
            ? ", which may be the off-beat"
            : string.Empty;

        return $"{FoldSaid(autoWarp)}marker on beat {autoWarp.MarkerBeat + 1:0}: {bar}{offBeat}{beat}";
    }

    private static string FoldSaid(WrittenAutoWarp autoWarp) =>
        autoWarp.Fold is { } fold
            ? $"read {Hundredths(autoWarp.ReadBpm)}, {(fold.Doubled ? "doubled" : "halved")} to {Hundredths(autoWarp.Bpm)} ({(fold.Doubled ? "below the " + fold.Limit + " BPM floor" : "above the " + fold.Limit + " BPM ceiling")}); "
            : string.Empty;

    private static string ReadSaid(WrittenAutoWarp autoWarp) =>
        autoWarp is { Fold.Doubled: false } ? string.Empty
        : autoWarp.ReadMarkerBeat is { } said ? $" (beatdetect said beat {said + 1:0})"
        : string.Empty;

    private static string Hundredths(double value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);

    public WarpChip Chip(StemWarp stem) =>
        stem.Owner switch
        {
            WarpOwner.Yours or WarpOwner.Borrowed => new("Your warp", ChipStyle.Filled),
            WarpOwner.Shifted => new("Shifted from the mix", ChipStyle.Outlined),
            WarpOwner.AutoWarp => new("Auto warp", ChipStyle.Auto),
            WarpOwner.Unwarped => new("Warp off", ChipStyle.Dashed),
            WarpOwner.LiveAnalysis => new("Live's analysis", ChipStyle.Dashed),
            WarpOwner.WaitingForLive => new("Waiting for Live", ChipStyle.Amber),
            WarpOwner.PuttingBack => new("Putting the warp back", ChipStyle.Teal),
            _ => new("No warp yet", ChipStyle.Faint),
        };

    public string Sub(StemWarp stem) =>
        stem.Owner switch
        {
            WarpOwner.Yours
            {
                SavedHere: not null,
                Saved: var saved,
                LentTo: { Count: > 0 } lentTo
            } => $"saved in crateside {Day(saved)} · lent to {Names(lentTo)}{Differs(stem)}",
            WarpOwner.Yours { SavedHere: not null, Saved: var saved } =>
                $"saved in crateside {Day(saved)}{Differs(stem)}",
            WarpOwner.Yours(var saved, _, not null) =>
                $"saved over crateside's · {Day(saved)}{Differs(stem)}",
            WarpOwner.Yours(var saved, { Count: > 0 } lentTo, _) =>
                $"saved {Day(saved)} · lent to {Names(lentTo)}{Differs(stem)}",
            WarpOwner.Yours(var saved, _, _) => $"saved {Day(saved)}{Differs(stem)}",
            WarpOwner.Borrowed(_, var written) => $"saved {Day(written)}",
            WarpOwner.Shifted(var written, var shift) =>
                $"{Offset(shift.Milliseconds)} · {Day(written)}",
            WarpOwner.AutoWarp => "one marker · not finished",
            WarpOwner.Unwarped => "gain and color only · warp it by hand",
            WarpOwner.LiveAnalysis => "not saved, so Live ignores it",
            WarpOwner.WaitingForLive => "preview it in Live",
            WarpOwner.PuttingBack => "Live opened it",
            _ => "Live has not opened it",
        };

    public string Sentence(StemWarp stem) =>
        stem.Owner switch
        {
            WarpOwner.Yours { SavedHere: { } here, LentTo: var lentTo } =>
                $"Saved in crateside on {Day(here.At.LocalDateTime)}, {WhatSaved(here.Edits)}.{Lends(lentTo)}{FollowsUntil(stem)}",
            WarpOwner.Yours(var saved, _, { } over) =>
                $"crateside {WhatItWrote(over)} on {Day(over.Written.ToLocalTime())}; you saved over it in Live on {Day(saved)}, so it is yours now.{FollowsUntil(stem)}",
            WarpOwner.Yours(var saved, { Count: > 0 } lentTo, _) =>
                $"Saved in Live on {Day(saved)}. crateside lends it to {Names(lentTo)}.",
            WarpOwner.Yours(var saved, _, _) =>
                $"Saved in Live on {Day(saved)}.{FollowsUntil(stem)}",
            WarpOwner.Borrowed(var from, var written) =>
                $"crateside copied {Name(from)}'s warp on {Day(written)}. Unchanged since.",
            WarpOwner.Shifted(var written, var shift) =>
                $"Shifted from the mix's warp by {Offset(shift.Milliseconds)} on {Day(written)}, from where the two files line up.{ClipStartMoved(shift)}",
            WarpOwner.AutoWarp =>
                $"One marker at crateside's reading{AutoWarpTempo(stem)}, so dropping it into an empty set sets the set's tempo. Not a finished warp: warp it in Live and press Save Default Clip.",
            WarpOwner.Unwarped(var written, { } because) =>
                $"crateside saved its clip with Warp off on {Day(written)}, so it comes in at the loudness target in its color. It has no auto warp because {because}: warp it in Live and press Save Default Clip.",
            WarpOwner.Unwarped(var written, _) =>
                $"crateside saved its clip with Warp off on {Day(written)}, so it comes in at the loudness target in its color. One tempo does not hold on its beats, or it is not read yet, so it has no auto warp: warp it in Live and press Save Default Clip.",
            WarpOwner.LiveAnalysis =>
                "Live has opened it, but no warp is saved. Live ignores these markers until you press Save Default Clip.",
            WarpOwner.WaitingForLive =>
                "Its warp file is in the Recycle Bin. Preview it in Live's browser and Live writes a fresh one; crateside then puts the warp back.",
            WarpOwner.PuttingBack =>
                "Live wrote a fresh file. crateside puts the warp back shortly.",
            _ => "Live has not opened this file, so there is no warp and no overview yet.",
        };

    /// <summary>Whether re-applying would change anything: a sibling holds a warp of the user's, and this stem's differs from it.</summary>
    public bool CanReapply(StemWarp stem) =>
        group.Lender is { Owner: WarpOwner.Yours } lender
        && lender != stem
        && stem.Owner switch
        {
            WarpOwner.Yours => group.PartsFrom(stem) is not null,
            WarpOwner.LiveAnalysis or WarpOwner.AutoWarp or WarpOwner.Unwarped => true,
            _ => false,
        };

    public string ReapplyStatus(StemWarp stem) =>
        (CanReapply(stem), stem.Owner, group.Lender) switch
        {
            (true, WarpOwner.Yours, { } lender) =>
                $"Writes {Name(lender.Path)}'s warp over yours again. Yours is backed up first.",
            (true, WarpOwner.AutoWarp, { } lender) =>
                $"Writes {Name(lender.Path)}'s warp over the auto warp. The auto warp is backed up first.",
            (true, WarpOwner.Unwarped, { } lender) =>
                $"Writes {Name(lender.Path)}'s warp over the clip with Warp off. It is backed up first.",
            (true, _, { } lender) =>
                $"Writes {Name(lender.Path)}'s warp over Live's analysis again. Live's is backed up first.",
            (_, WarpOwner.Yours(_, { Count: > 0 }, _), _) =>
                "Nothing to re-apply: this is the warp crateside lends.",
            (_, WarpOwner.Yours, _) => "Nothing to re-apply: crateside has lent this stem nothing.",
            (_, WarpOwner.Borrowed(var from, _), _) =>
                $"Nothing to re-apply: it is still {Name(from)}'s warp, unchanged.",
            (_, WarpOwner.AutoWarp or WarpOwner.LiveAnalysis or WarpOwner.Unwarped, _) =>
                "Nothing to lend yet: no stem of this upload has a saved warp.",
            _ => "Nothing to re-apply.",
        };

    public string ReapplyQuestion(StemWarp stem) =>
        (stem.Owner, group.Lender) switch
        {
            (WarpOwner.Yours(var saved, _, _), { } lender) =>
                $"Replace your warp on {Name(stem.Path)} with {Name(lender.Path)}'s? Yours ({"marker".ToQuantity(stem.Markers.Count)}, saved {Day(saved)}) is backed up first.",
            (_, { } lender) =>
                $"Replace what {Name(stem.Path)} holds with {Name(lender.Path)}'s warp? It is backed up first.",
            _ => string.Empty,
        };

    public string ReapplyConfirm(StemWarp stem) =>
        stem.Owner is WarpOwner.Yours ? "Replace my warp" : "Replace";

    /// <summary>Whether the track has a warp of the user's, on a stem it is warped by, measured off its tempo (#96).</summary>
    public bool CanTrueUp(TrackTempo? tempo) =>
        group.Lender is { IsAuthority: true, Owner: WarpOwner.Yours }
        && tempo is { Off.DriftMs: not null };

    public string TrueUpStatus(TrackTempo tempo, TrueUpPlan.Retype plan) =>
        tempo.Off is { } off
            ? $"Runs {TempoFormat.Offset(tempo.Measured, off.Bpm)}, so its grid falls {Math.Abs(plan.Verdict.DriftMs):0} ms {(plan.Verdict.DriftMs < 0 ? "behind" : "ahead")} by the end. Retypes it to {Thousandths(plan.Verdict.Bpm)} and lines it up with {Transients(plan)}. Yours is backed up first."
            : string.Empty;

    public string TrueUpQuestion(TrueUpPlan.Retype plan) =>
        $"Retype your warp from {Figure(plan.Verdict.WarpBpm)} to {Thousandths(plan.Verdict.Bpm)} and line its first beat up with {Transients(plan)}? The grid moves by up to {Math.Abs(plan.Verdict.DriftMs):0} ms, most at the end."
        + (
            plan.Lent.Count > 0
                ? $" {Names(plan.Lent)} {(plan.Lent.Count is 1 ? "borrows this warp and moves" : "borrow this warp and move")} with it."
                : string.Empty
        )
        + (
            group.Lender is { Owner: WarpOwner.Yours(var saved, _, _), Markers.Count: var markers }
                ? $" Yours ({"marker".ToQuantity(markers)}, saved {Day(saved)}) is backed up first."
                : " Yours is backed up first."
        );

    public static string TrueUpWorking(TrueUpPlan.Retype plan) =>
        $"Retyping the warp to {Thousandths(plan.Verdict.Bpm)}… Yours is backed up.";

    private string Transients(TrueUpPlan.Retype plan) =>
        plan.PhasedFrom is null ? $"{Name(group.Lender!.Path)}'s transients" : "the drums";

    private static string Figure(double bpm) => bpm.ToString("0.###", CultureInfo.InvariantCulture);

    public static string TrueUpRefusal(TrueUpPlan plan) =>
        plan switch
        {
            TrueUpPlan.Left(TrueUpReason.DoesNotHold) =>
                $"Not offered: the grid would not hold within {WarpTrueUp.HoldsWithinMs:0} ms all through the track.",
            TrueUpPlan.Left(TrueUpReason.WithinNoise) =>
                "Not offered: the warp already holds against the audio.",
            TrueUpPlan.Left(TrueUpReason.Steps) =>
                "Not offered: the grid steps partway through, which a new tempo does not fix.",
            TrueUpPlan.Left => "Not offered: crateside could not check the warp against the audio.",
            TrueUpPlan.Disagree =>
                "Not offered: the stems the track is warped by hold different warps.",
            TrueUpPlan.Failed(var error) => $"Not offered: {error}",
            _ => "Not offered.",
        };

    public static string TrueUpDone(TrueUpOutcome outcome, string ago) =>
        outcome switch
        {
            TrueUpOutcome.Retyped(var bpm, _) =>
                $"Trued up {ago}: {Thousandths(bpm)}, holding within {WarpTrueUp.HoldsWithinMs:0} ms all through the track. Your previous warp is backed up.",
            TrueUpOutcome.Changed =>
                "Not retyped: the warp was saved again since crateside looked at it.",
            TrueUpOutcome.Failed(var error) => $"Not retyped: {error}",
            _ => "Not retyped.",
        };

    private static string Thousandths(double bpm) =>
        bpm.ToString("0.000", CultureInfo.InvariantCulture);

    public static bool CanLetLiveAnalyze(StemWarp stem) =>
        stem.Sidecar is not null
        && stem.Owner is not (WarpOwner.WaitingForLive or WarpOwner.PuttingBack);

    public string LetLiveStatus(StemWarp stem, string folder) =>
        stem.Owner switch
        {
            WarpOwner.WaitingForLive =>
                $"Preview {Name(stem.Path)} in Live's browser ({folder}). Live writes a fresh file, and crateside puts the warp back shortly.",
            WarpOwner.PuttingBack => "Live wrote a fresh file · putting the warp back…",
            _ when stem.Sidecar is null => "No warp file yet: Live has not opened this stem.",
            _ =>
                "Sends this stem's warp file to the Recycle Bin, so Live analyzes it afresh with its own transients. crateside then puts the warp back.",
        };

    public string LetLiveQuestion(StemWarp stem) =>
        $"Send {Name(stem.Path)}'s warp file to the Recycle Bin? Until Live opens the stem again, it has no warp.";

    public string MarkersNote(StemWarp stem) =>
        (stem.Owner, group.PartsFrom(stem), group.Lender) switch
        {
            (WarpOwner.Borrowed(var from, _), _, _) => $"same as {Name(from)}",
            (_, not null, _) => "its own",
            (_, null, { } lender) when lender == stem || stem.IsWarped => "shared by the group",
            _ => string.Empty,
        };

    public static string TransientsNote(StemWarp stem) =>
        stem.TransientOrigin switch
        {
            null => "Live's",
            { Detector: not null } => "crateside's",
            _ => "from the earlier cut",
        };

    public string Name(string path) =>
        group.Stems.FirstOrDefault(stem =>
            string.Equals(stem.Path, path, StringComparison.OrdinalIgnoreCase)
        )
            is { } stem
            ? nameOf(stem.Path)
            : StemFileName.PresetOf(path) ?? "the source";

    private string Names(IEnumerable<string> paths) => paths.Select(Name).Humanize();

    private string Differs(StemWarp stem) =>
        group.PartsFrom(stem) is { } parts
            ? $" · differs from {TempoFormat.Clock(parts)}"
            : string.Empty;

    private string Lends(IReadOnlyList<string> lentTo) =>
        lentTo is { Count: > 0 } ? $" crateside lends it to {Names(lentTo)}." : string.Empty;

    private static string WhatSaved(SavedEdits edits) =>
        $"from {(edits.FromAutoWarp ? "crateside's auto warp" : "the saved warp")}: {Changes(edits)}";

    /// <summary>A shift in beats, said in whole beats and sixteenths: "a beat", "an eighth", "a beat and a sixteenth".</summary>
    private static string BeatsSaid(double beats)
    {
        var sixteenths = (int)Math.Round(beats * 4);
        var (whole, rest) = (sixteenths / 4, sixteenths % 4);
        var part = rest switch
        {
            1 => "a sixteenth",
            2 => "an eighth",
            3 => "three sixteenths",
            _ => null,
        };
        var beatsPart = whole switch
        {
            0 => null,
            1 => "a beat",
            _ => $"{whole.ToWords()} beats",
        };

        return string.Join(" and ", new[] { beatsPart, part }.OfType<string>());
    }

    /// <summary>The edits in the edit bar's order: bar, nudge, tempo, clip start; "no edits" for none.</summary>
    public static string Changes(SavedEdits edits)
    {
        List<string> changes = [];

        if (edits.BarShift is not 0)
            changes.Add(
                $"bar {BeatsSaid(Math.Abs(edits.BarShift))} {(edits.BarShift > 0 ? "later" : "earlier")}"
            );

        if (edits.NudgeMs is not 0)
            changes.Add(
                edits.NudgeMs.ToString("+0.##;-0.##", CultureInfo.InvariantCulture) + " ms"
            );

        if (Math.Abs(edits.TempoFactor - 1) > 1e-9)
            changes.Add(
                Math.Abs(edits.TempoFactor - 0.5) < 1e-9 ? "tempo halved"
                : Math.Abs(edits.TempoFactor - 2) < 1e-9 ? "tempo doubled"
                : $"tempo ×{edits.TempoFactor.ToString("0.###", CultureInfo.InvariantCulture)}"
            );

        if (edits.ClipStartBar is { } bar)
            changes.Add($"clip start bar {bar}");

        return changes is [] ? "no edits" : string.Join(", ", changes);
    }

    private string FollowsUntil(StemWarp stem) =>
        (group.PartsFrom(stem), group.Lender) switch
        {
            ({ } parts, { } lender) =>
                $" It follows {Name(lender.Path)} up to {TempoFormat.Clock(parts)}, then has markers of its own.",
            _ => string.Empty,
        };

    private string WhatItWrote(WrittenWarp warp) =>
        warp switch
        {
            { From: { } from } => $"lent it {Name(from)}'s warp",
            { IsUnwarped: true, WarpOffBecause: { } because } =>
                $"saved its clip with Warp off ({because})",
            { IsUnwarped: true } => "saved its clip with Warp off",
            _ => "gave it an auto warp",
        };

    private static string AutoWarpTempo(StemWarp stem) =>
        stem.Sidecar?.Warp.TempoAt(0) is { } bpm ? $", {Tempo(bpm)}" : string.Empty;
}

public sealed record WarpChip(string Label, ChipStyle Style);

public enum ChipStyle
{
    Filled,
    Outlined,
    Dashed,
    Faint,
    Amber,
    Teal,
    Auto,
}
