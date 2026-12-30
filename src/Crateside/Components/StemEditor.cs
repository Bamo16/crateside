using Crateside.Core;
using Crateside.Core.Imports;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;
using Humanizer;

namespace Crateside.Components;

/// <summary>
/// The picker's state and its edits, shared by the list and the confirm wherever a page mounts
/// them, so the row and Track details cannot drift apart (#21).
/// </summary>
public sealed class StemEditor(
    TrackInstructionStore instructions,
    StemRecut recut,
    SourceAdd sources,
    SampleAdoption adoption,
    StageSignals signals,
    TracksService tracks,
    PresetCatalogReader presetReader,
    ActionLog actions,
    SeparationInterlock interlock
) : IDisposable
{
    public const string AdoptNote =
        "crateside writes this file's provenance once, where it is, and the track keeps it. "
        + "Nothing can make it again, so dropping it from the plan later deletes it.";

    private readonly CancellationTokenSource _circuit = new();

    /// <summary>
    /// Plans ticked here that the rows have not caught up with yet, so a tick shows at once and the
    /// next one builds on it rather than on a plan a rescan has still to bring back.
    /// </summary>
    private readonly Dictionary<string, StemPlan> _ticked = [with(StringComparer.Ordinal)];

    private StemPlan _wanted = StemPlan.Default;

    /// <summary>The user picked the type, so the title no longer gets a say.</summary>
    private bool _addTypeChosen;

    /// <summary>The label crateside last filled in, which it may replace; one the user typed it may not.</summary>
    private string? _addLabelOffered;

    /// <summary>The video whose title was last asked for.</summary>
    private string? _titleOf;

    private string? AddTitle { get; set; }
    private bool _readingTitle;

    /// <summary>Raised after every change, on whatever thread made it.</summary>
    public event Action? Changed;

    /// <summary>Raised when the picker opens, so the page can close whatever else was open.</summary>
    public event Action? Opened;

    public bool Working { get; private set; }

    public string? Problem { get; private set; }

    /// <summary>What the separator can make. Empty until loaded, or when it could not be asked.</summary>
    public PresetCatalog Presets { get; private set; } = PresetCatalog.Empty;

    /// <summary>The track whose picker is open, or null when none is.</summary>
    public string? Picking { get; private set; }

    public RecutPlan? Plan { get; private set; }

    /// <summary>The track whose add-a-source form is open, or null when none is.</summary>
    public string? Adding { get; private set; }

    public string AddUrl { get; private set; } = string.Empty;
    public string AddLabel { get; private set; } = string.Empty;
    public AddPlan? AddPlan { get; private set; }

    public bool DownloadsPaused => sources.DownloadsPaused;

    public bool AsksForPremium => sources.AsksForPremium;
    public SampleType? AddType { get; private set; }

    /// <summary>What the upload offers, once it has been asked and found wanting.</summary>
    public ProbedSource? Shortfall { get; private set; }

    /// <summary>The track whose adopt-a-file form is open, or null when none is.</summary>
    public string? Adopting { get; private set; }

    public IReadOnlyList<string> AdoptCandidates { get; private set; } = [];
    public string? AdoptPath { get; private set; }
    public SampleType? AdoptType { get; private set; }
    public AdoptPlan? AdoptPlan { get; private set; }

    public string? TitleNote =>
        _readingTitle ? "Reading the upload's title…"
        : AddTitle is not { } title ? null
        : _addTypeChosen || AddType is null ? $"“{title}”"
        : $"“{title}”, so {AddType} is suggested";

    public async Task LoadAsync() => Presets = await presetReader.ReadAsync(_circuit.Token);

    public bool IsPicking(TrackRow row) => Picking == row.TrackKey;

    /// <summary>A tick has moved, so the page shows the confirm instead of what happens next.</summary>
    public bool IsConfirming(TrackRow row) => IsPicking(row) && Plan is not null;

    /// <summary>The track's files as lines to tick, against the plan being edited or its own.</summary>
    public StemPicker PickerFor(TrackRow row) =>
        StemPicker.For(row, Presets, IsPicking(row) ? _wanted : PlanOf(row));

    /// <summary>Closes everything, as when the page moves to another track.</summary>
    public void Reset()
    {
        Problem = null;
        CancelPicking();
    }

    /// <summary>Opens the picker, or shuts it again. Looking is not the start of anything.</summary>
    public void TogglePicking(TrackRow row)
    {
        Problem = null;

        if (IsPicking(row))
        {
            CancelPicking();
            return;
        }

        Picking = row.TrackKey;
        _wanted = StemPicker.For(row, Presets).Wanted;
        Plan = null;

        Opened?.Invoke();
        Changed?.Invoke();
    }

    public void CancelPicking()
    {
        Picking = null;
        _wanted = StemPlan.Default;
        Plan = null;

        CancelAdding();
        CancelAdopting();
    }

    /// <summary>
    /// Ticks one line: recorded at once before separation, only proposed after it, when the
    /// confirm is what spends anything.
    /// </summary>
    public void Toggle(TrackRow row, StemChoice line)
    {
        // A library file goes only once the cut is done: the separator may be writing beside it.
        if (line.IsPinned || (row.IsCutInFlight && line.IsInLibrary))
            return;

        if (row.IsCutInFlight)
        {
            ToggleInFlight(row, line);
            Changed?.Invoke();

            return;
        }

        var plan = IsPicking(row) ? _wanted : StemPicker.KeepingLibrary(PlanOf(row), row);

        var wanted = line switch
        {
            // Unticking an added source drops it from the plan; there is nothing to re-fetch,
            // so it is never ticked back on from here.
            { AddedSource: { } added } => plan.Dropping(added.Label),
            { Kind: StemKind.Source } => plan.TogglingSource(),
            _ => plan.Toggling(line.PresetId!),
        };

        if (row.CanChangePlan)
        {
            // Nothing has been made, so there is nothing to confirm and nothing to lose.
            instructions.SetPlan(row.TrackKey, wanted);
            actions.Record(row.TrackKey, UserActionKind.PlanChanged, line.Label);

            _ticked[row.TrackKey] = wanted;

            if (IsPicking(row))
                _wanted = wanted;

            // Producing what was just ticked is a copy or a fetch, not a wait: without this the
            // stage is part-way through a two-minute idle delay and would not look again (#48).
            signals.Wake(JobStage.Download, JobStage.Separation);

            RefreshSoon();
            Changed?.Invoke();

            return;
        }

        _wanted = wanted;

        // A short track has something to confirm even when the plan is unchanged: making up the
        // shortfall is a re-cut of its own (#38).
        Plan =
            wanted.AsksTheSameAs(row.Plan) && !row.IsShort
                ? null
                : recut.PlanFor(row.TrackKey, wanted, Presets, row.Inventory);

        Changed?.Invoke();
    }

    public Task ConfirmRecutAsync(TrackRow row) =>
        WorkAsync(async () =>
        {
            var picker = PickerFor(row);
            var outcome = recut.Apply(row.TrackKey, _wanted, Presets, row.Inventory);

            Problem = outcome.Problem ?? outcome.Note;

            if (outcome.Succeeded)
            {
                actions.Record(
                    row.TrackKey,
                    UserActionKind.Recut,
                    $"{picker.Adding} new, {picker.Removing} removed",
                    picker.Adding > 0 ? JobStage.Separation : null
                );
                CancelPicking();
            }

            // A worker part-way through its two-minute idle wait would not look again.
            signals.Wake(JobStage.Download, JobStage.Separation);

            await tracks.RefreshAsync(_circuit.Token);
        });

    /// <summary>Opens the confirmation for re-cutting the track as the Instrumental recipe, which drops its vocal and instrumental stems (ADR 0077).</summary>
    public void SwitchToInstrumental(TrackRow row)
    {
        Problem = null;
        Picking = row.TrackKey;
        _wanted = StemPicker.SwitchingToInstrumental(PlanOf(row));
        Plan = recut.PlanFor(row.TrackKey, _wanted, Presets, row.Inventory);

        Opened?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>
    /// Undoes LRCLIB's Instrumental recipe: the usual plan, stated so the answer is not applied
    /// again, or the re-cut to it once something has been made (ADR 0117).
    /// </summary>
    public Task SeparateInFullAsync(TrackRow row) =>
        WorkAsync(async () =>
        {
            if (!row.CanChangePlan)
            {
                Problem = null;
                Picking = row.TrackKey;
                _wanted = StemPlan.Default;
                Plan = recut.PlanFor(row.TrackKey, _wanted, Presets, row.Inventory);

                Opened?.Invoke();
                Changed?.Invoke();

                return;
            }

            instructions.SetPlan(row.TrackKey, StemPlan.Default);
            _ticked[row.TrackKey] = StemPlan.Default;
            actions.Record(row.TrackKey, UserActionKind.PlanChanged, "separate in full");
            signals.Wake(JobStage.Download, JobStage.Separation);

            await tracks.RefreshAsync(_circuit.Token);
        });

    /// <summary>Makes the separation source a keeper in the plan and asks for the re-cut that copies it into the library (ADR 0094).</summary>
    public Task KeepMixAsync(TrackRow row) =>
        WorkAsync(async () =>
        {
            var wanted = PlanOf(row) with { KeepSource = true };

            if (row.CanChangePlan || row.IsCutInFlight)
            {
                instructions.SetPlan(row.TrackKey, wanted);
                _ticked[row.TrackKey] = wanted;
                actions.Record(row.TrackKey, UserActionKind.PlanChanged, "keep the mix");
                signals.Wake(JobStage.Download);
            }
            else
            {
                var outcome = recut.Apply(
                    row.TrackKey,
                    StemPicker.KeepingLibrary(wanted, row),
                    Presets,
                    row.Inventory
                );

                Problem = outcome.Problem ?? outcome.Note;

                if (outcome.Succeeded)
                    actions.Record(
                        row.TrackKey,
                        UserActionKind.Recut,
                        "kept the mix as Source",
                        JobStage.Separation
                    );

                signals.Wake(JobStage.Download, JobStage.Separation);
            }

            await tracks.RefreshAsync(_circuit.Token);
        });

    /// <summary>Makes what the plan already asks for and disk lacks, leaving the plan as it is.</summary>
    public Task CutShortfallAsync(TrackRow row) =>
        WorkAsync(async () =>
        {
            Problem = recut
                .Apply(
                    row.TrackKey,
                    StemPicker.KeepingLibrary(row.Plan, row),
                    Presets,
                    row.Inventory
                )
                .Problem;

            if (Problem is null)
                actions.Record(
                    row.TrackKey,
                    UserActionKind.ShortfallCut,
                    Missing(row),
                    JobStage.Separation
                );

            signals.Wake(JobStage.Separation);

            await tracks.RefreshAsync(_circuit.Token);
        });

    public string Missing(TrackRow row) =>
        string.Join(", ", row.Shortfall.Presets.Select(id => Presets.ById(id)?.DisplayName ?? id));

    public void StartAdding(TrackRow row)
    {
        CancelAdding();
        CancelAdopting();

        Problem = null;
        Adding = row.TrackKey;
        Changed?.Invoke();
    }

    /// <summary>Takes an added source that waited, though its upload has no Premium audio.</summary>
    public void TakeSource(TrackRow row, string label)
    {
        instructions.SetPlan(row.TrackKey, row.Plan.Taking(label));
        signals.Wake(JobStage.Download);
        _ = tracks.RefreshAsync(_circuit.Token);
    }

    /// <summary>Takes a source that never arrived off the plan.</summary>
    public void DropSource(TrackRow row, string label)
    {
        instructions.SetPlan(row.TrackKey, row.Plan.Dropping(label));
        _ = tracks.RefreshAsync(_circuit.Token);
    }

    public void CancelAdding()
    {
        Adding = null;
        AddUrl = string.Empty;
        AddLabel = string.Empty;
        AddPlan = null;
        Shortfall = null;
        AddType = null;
        _addTypeChosen = false;
        _addLabelOffered = null;
        _titleOf = null;
        AddTitle = null;
        _readingTitle = false;
        Changed?.Invoke();
    }

    /// <summary>Re-reads what adding would do on every keystroke, so the refusal arrives early.</summary>
    public void OnAdd(TrackRow row, string? url = null, string? label = null)
    {
        AddUrl = url ?? AddUrl;
        AddLabel = label ?? AddLabel;
        Shortfall = null;

        if (YouTubeUrl.TryGetVideoId(AddUrl, out var trackKey) && trackKey != _titleOf)
            _ = ReadTitleAsync(row, trackKey);

        Replan(row);
        Changed?.Invoke();
    }

    public void ChooseType(TrackRow row, SampleType type)
    {
        _addTypeChosen = true;
        Offer(type);
        Replan(row);
        Changed?.Invoke();
    }

    /// <summary>
    /// Adds the source, or comes back with what the upload actually offers before anything is
    /// fetched (ADR 0019).
    /// </summary>
    public Task ConfirmAddAsync(TrackRow row, bool anyway = false) =>
        WorkAsync(async () =>
        {
            var outcome = await sources.ApplyAsync(
                row.Facts,
                AddUrl,
                AddLabel,
                AddType,
                anyway,
                _circuit.Token
            );

            Problem = outcome.Problem;
            Shortfall = outcome.Shortfall;

            if (outcome.Succeeded)
            {
                actions.Record(
                    row.TrackKey,
                    UserActionKind.SourceAdded,
                    outcome.Fold is { } fold
                        ? $"{AddLabel} · {AddUrl} · folded in {fold.DisplayName}"
                        : $"{AddLabel} · {AddUrl}",
                    JobStage.Download
                );
                CancelPicking();
                signals.Wake(JobStage.Download);
            }

            await tracks.RefreshAsync(_circuit.Token);
        });

    public void StartAdopting(TrackRow row)
    {
        CancelAdding();
        CancelAdopting();

        Problem = null;
        Adopting = row.TrackKey;
        AdoptCandidates = adoption.Candidates();
        Changed?.Invoke();
    }

    public void CancelAdopting()
    {
        Adopting = null;
        AdoptCandidates = [];
        AdoptPath = null;
        AdoptType = null;
        AdoptPlan = null;
        Changed?.Invoke();
    }

    public void OnAdopt(TrackRow row, string? path)
    {
        AdoptPath = path is { Length: > 0 } ? path : null;
        AdoptType = SampleTypes.InferredFrom(StemFileName.PresetOf(AdoptPath ?? string.Empty));
        AdoptPlan = adoption.PlanFor(row.Facts, AdoptPath, AdoptType);
        Changed?.Invoke();
    }

    public void ChooseAdoptType(TrackRow row, SampleType type)
    {
        AdoptType = type;
        AdoptPlan = adoption.PlanFor(row.Facts, AdoptPath, AdoptType);
        Changed?.Invoke();
    }

    public Task ConfirmAdoptAsync(TrackRow row) =>
        WorkAsync(async () =>
        {
            Problem = adoption.Apply(row.Facts, AdoptPath, AdoptType);

            if (Problem is null)
            {
                actions.Record(
                    row.TrackKey,
                    UserActionKind.SampleAdopted,
                    Path.GetFileName(AdoptPath)
                );
                CancelAdopting();
            }

            await tracks.RefreshAsync(_circuit.Token);
        });

    /// <summary>What an added source is, said where the boxes to describe one are.</summary>
    public static string AddNote(TrackRow row, bool asksForPremium = false) =>
        "Another file of this song, kept whole and never separated. "
        + (
            asksForPremium
                ? "crateside asks YouTube for its Premium audio, and asks you first if it has none. "
                : string.Empty
        )
        + "The ledger records it as this "
        + "song so it stages beside the stems"
        + (
            row.Key is { } key
                ? $" and takes the key, {KeyText.Spell(key)}."
                : ", and takes the key once this track has one."
        )
        + " No quota, no GPU.";

    /// <summary>What the GPU is being asked for, or nothing where it is not being asked.</summary>
    public static string Cost(SeparationRecipe recipe) =>
        recipe.Passes is 0
            ? string.Empty
            : $"{"pass".ToQuantity(recipe.Passes)} on the GPU, about {recipe.Estimate.Humanize()}.";

    public void Dispose()
    {
        _circuit.Cancel();
        _circuit.Dispose();
    }

    private StemPlan PlanOf(TrackRow row)
    {
        if (!_ticked.TryGetValue(row.TrackKey, out var ticked))
            return row.Plan;

        if (!ticked.AsksTheSameAs(row.Plan))
            return ticked;

        _ticked.Remove(row.TrackKey);

        return row.Plan;
    }

    /// <summary>
    /// Records a tick on a track already in a cut and makes nothing; unticking a coming preset
    /// stops or narrows the cut, and a file on disk waits for it to finish (ADR 0027, ADR 0120).
    /// </summary>
    private void ToggleInFlight(TrackRow row, StemChoice line)
    {
        Problem = null;

        if (line.IsWanted)
        {
            UntickInFlight(row, line);

            return;
        }

        var wanted = line is { Kind: StemKind.Source }
            ? PlanOf(row).TogglingSource()
            : PlanOf(row).Toggling(line.PresetId!);

        if (line.PresetId is { } reticked && Presets.ById(reticked) is { } preset)
            interlock.Retick(row.TrackKey, preset.DisplayName);

        instructions.SetPlan(row.TrackKey, wanted);

        _ticked[row.TrackKey] = wanted;
        _wanted = wanted;
        Plan = null;

        // A kept source is a copy the download stage makes whatever the GPU is doing.
        signals.Wake(JobStage.Download);

        RefreshSoon();
    }

    private void UntickInFlight(TrackRow row, StemChoice line)
    {
        if (line is not { State: StemState.Coming, Kind: StemKind.Preset, PresetId: { } presetId })
        {
            Problem = "crateside is cutting this track. You can drop files once it has finished.";

            return;
        }

        var wanted = PlanOf(row).Toggling(presetId);

        if (wanted is { IsEmpty: true, AddedSources.Count: 0 })
        {
            Problem = "A track has to keep something.";

            return;
        }

        instructions.SetPlan(row.TrackKey, wanted);
        actions.Record(row.TrackKey, UserActionKind.PlanChanged, line.Label);

        _ticked[row.TrackKey] = wanted;
        _wanted = wanted;
        Plan = null;

        var outcome = interlock.Untick(
            row.TrackKey,
            wanted,
            presetId,
            Presets.ById(presetId)?.DisplayName
        );

        // A stopped cut is owed again, and the stage would otherwise idle for two minutes first.
        if (outcome is UntickOutcome.Stopped)
            signals.Wake(JobStage.Separation);

        RefreshSoon();
    }

    /// <summary>Rebuilds the rows without holding up the click that asked for it.</summary>
    private void RefreshSoon() =>
        _ = Task.Run(async () =>
        {
            try
            {
                await tracks.RefreshAsync(_circuit.Token);
            }
            catch (OperationCanceledException) { }
        });

    /// <summary>Suggests a type from what the upload is called, until the user has picked one.</summary>
    private async Task ReadTitleAsync(TrackRow row, string trackKey)
    {
        _titleOf = trackKey;
        AddTitle = null;
        _readingTitle = true;

        if (!_addTypeChosen)
            AddType = null;

        string? title;

        try
        {
            title = await sources.TitleOfAsync(trackKey, _circuit.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // The URL moved on while this was being asked.
        if (_titleOf != trackKey || Adding != row.TrackKey)
            return;

        _readingTitle = false;
        AddTitle = title;

        if (!_addTypeChosen && SampleTypes.InferredFrom(title) is { } inferred)
            Offer(inferred);

        Replan(row);
        Changed?.Invoke();
    }

    private void Offer(SampleType type)
    {
        AddType = type;

        if (AddLabel.Length > 0 && AddLabel != _addLabelOffered)
            return;

        AddLabel = SampleTypes.LabelFor(type);
        _addLabelOffered = AddLabel;
    }

    /// <summary>A fold whose file is on disk is offered the label in its name, so the file keeps it.</summary>
    private void Replan(TrackRow row)
    {
        AddPlan = sources.PlanFor(row.Facts, AddUrl, AddLabel, AddType);

        if (
            AddPlan.Fold is not { FileLabel: { } kept }
            || kept == AddLabel
            || (AddLabel.Length > 0 && AddLabel != _addLabelOffered)
        )
            return;

        AddLabel = _addLabelOffered = kept;
        AddPlan = sources.PlanFor(row.Facts, AddUrl, AddLabel, AddType);
    }

    /// <summary>What folding the other song in does, said before it is done (ADR 0111).</summary>
    public static string FoldNote(SongFold fold, string label) =>
        $"The ledger has this video as {fold.DisplayName}. Folding it in ends it as a track of its "
        + "own: its verdicts stay in the ledger but no longer decide anything, and neither song is "
        + "judged again. "
        + fold switch
        {
            { Files: [] } => $"Its audio is downloaded as this track's {label}.",
            { Renaming: [var move, ..] } =>
                $"{Path.GetFileName(move.From)} becomes this track's {label}, renamed {Path.GetFileName(move.To)}.",
            { Files: [var file, ..] } =>
                $"{Path.GetFileName(file)} is already on disk and becomes this track's {label} as it is.",
        }
        + " No quota, no GPU.";

    private async Task WorkAsync(Func<Task> work)
    {
        Working = true;
        Problem = null;
        Changed?.Invoke();

        try
        {
            // Some work starts with seconds of synchronous file work; yield first so the page
            // shows it is busy before that begins.
            await Task.Yield();
            await work();
        }
        catch (OperationCanceledException) { }
        finally
        {
            Working = false;
            Changed?.Invoke();
        }
    }
}
