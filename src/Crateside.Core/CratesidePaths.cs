using Crateside.Core.Orchestration;

namespace Crateside.Core;

/// <summary>
/// Where crateside looks for the things it reads. Staging and Library start empty and are
/// chosen in Settings (ADR 0023).
/// </summary>
public sealed class CratesidePaths
{
    public const string SectionName = "Paths";

    private static readonly string MusicStems = Environment.SpecialFolder.MyMusic.GetFolderPath(
        "Stems"
    );

    /// <summary>
    /// When set, every folder and file crateside keeps its own state in, and the default Staging,
    /// Library and Ableton folders, sit under it instead of under the user's profile (ADR 0074).
    /// A path set by name still wins.
    /// </summary>
    public string DataRoot { get; set; } = string.Empty;

    /// <summary>The ffmpeg that reads beats: on PATH unless a build is pinned.</summary>
    public string BeatdetectFfmpeg { get; set; } = "ffmpeg";

    /// <summary>Where freshly separated stems land, awaiting the human-limited steps.</summary>
    public string StagingFolder
    {
        get => field is { Length: > 0 } chosen ? chosen : Rooted("Staging");
        set;
    } = string.Empty;

    /// <summary>Where stems go once the work on them is finished.</summary>
    public string LibraryFolder
    {
        get => field is { Length: > 0 } chosen ? chosen : Rooted("Library");
        set;
    } = string.Empty;

    /// <summary>
    /// Optional: the folder holding the user's Ableton sets, relinked when a track is renamed;
    /// empty means renames relink no sets.
    /// </summary>
    public string AbletonProjects
    {
        get => field is { Length: > 0 } chosen ? chosen : Rooted("Ableton");
        set;
    } = string.Empty;

    /// <summary>
    /// The folder holding Ableton's own file index, the database behind the browser. Read-only;
    /// Ableton owns it and holds it open.
    /// </summary>
    public string AbletonIndex
    {
        get =>
            field
            ?? (
                DataRoot is { Length: > 0 } root
                    ? Path.Combine(root, "state", "ableton-index")
                    : Environment.SpecialFolder.LocalApplicationData.GetFolderPath(
                        "Ableton",
                        "Live Database"
                    )
            );
        set;
    }

    /// <summary>The ffmpeg that decodes for madmom and edma, and the keydetect build a machine knowing none starts on.</summary>
    public string KeydetectFfmpeg { get; set; } = "ffmpeg";

    /// <summary>crateside's ledger of key verdicts, a SQLite file (docs/ledger.md).</summary>
    public string LedgerDatabase
    {
        get => field ?? Local("ledger.db");
        set;
    }

    /// <summary>The pages brief 31's lookup found again, one JSON line a track; read into the ledger once (ADR 0119).</summary>
    public string PageRefreshFile
    {
        get => field ?? Local("page-refresh.jsonl");
        set;
    }

    /// <summary>The ffmpeg builds crateside knows for each filter, and the one it pins for each.</summary>
    public string KnownBuildsFile
    {
        get => field ?? Roaming("builds.json");
        set;
    }

    /// <summary>The beats beatdetect has read, kept across restarts.</summary>
    public string BeatCache
    {
        get => field ?? Roaming("beats.json");
        set;
    }

    /// <summary>The tempos read from warped clips, kept across restarts.</summary>
    public string TempoCache
    {
        get => field ?? Roaming("tempos.json");
        set;
    }

    /// <summary>The tags read off stem files, kept across restarts so a start does not open every file again.</summary>
    public string StemTagCache
    {
        get => field ?? Local("stem-tags.json");
        set;
    }

    /// <summary>Videos YouTube reports gone or private, so their tracks stop counting as missing sources.</summary>
    public string UnavailableSourcesFile
    {
        get => field ?? Local("unavailable-sources.json");
        set;
    }

    /// <summary>The songs owed a fresh judgment.</summary>
    public string RejudgeFile
    {
        get => field ?? Roaming("rejudge.json");
        set;
    }

    /// <summary>Where a re-cut keeps the saved warps of the stems it removes until the new stems are handed off (ADR 0103).</summary>
    public string KeptWarpsFolder
    {
        get => field ?? Roaming("kept-warps");
        set;
    }

    /// <summary>The file the marks were kept in, read once by the import (ADR 0082).</summary>
    public string TrackMarksFile
    {
        get => field ?? Roaming("track-marks.json");
        set;
    }

    /// <summary>The Meter tags crateside last applied to each song's stems (#154).</summary>
    public string MetersFile
    {
        get => field ?? Roaming("meters.json");
        set;
    }

    /// <summary>The file the page choices were kept in, read once by the import (ADR 0082).</summary>
    public string PageChoicesFile
    {
        get => field ?? Roaming("page-choices.json");
        set;
    }

    /// <summary>The daily log files agents read instead of the terminal.</summary>
    public string LogsFolder
    {
        get => field ?? Local("logs");
        set;
    }

    /// <summary>The previews of the merge under review, one track's at a time (ADR 0125).</summary>
    public string MergePreviewsFolder
    {
        get => field ?? Local("merge-previews");
        set;
    }

    /// <summary>The loudness ffmpeg has read, kept across restarts.</summary>
    public string LoudnessCache
    {
        get => field ?? Roaming("loudness.json");
        set;
    }

    /// <summary>When crateside first looked at the DrumSep cuts; only sidecars written since are warped unasked.</summary>
    public string DrumCutsFile
    {
        get => field ?? Roaming("drum-cuts.json");
        set;
    }

    /// <summary>The sidecars crateside wrote, so it knows which are still its own.</summary>
    public string WrittenWarpsFile
    {
        get => field ?? Roaming("written-warps.json");
        set;
    }

    /// <summary>What was decided about each track's tuning.</summary>
    public string TuningFile
    {
        get => field ?? Roaming("tuning.json");
        set;
    }

    /// <summary>What measuring each added source against its mix found (ADR 0111).</summary>
    public string SourceOffsetsFile
    {
        get => field ?? Roaming("source-offsets.json");
        set;
    }

    /// <summary>What a swap carried onto the new file's stems and what is still owed them (ADR 0126).</summary>
    public string SwapCarriesFile
    {
        get => field ?? Roaming("swap-carries.json");
        set;
    }

    /// <summary>Where a swap's new file waits, measured against the current mix, until the user answers (ADR 0126).</summary>
    public string SwapCandidatesFolder
    {
        get => field ?? Local("swap-candidates");
        set;
    }

    /// <summary>The sidecars crateside retyped, so it knows which retypes still stand.</summary>
    public string RetypedWarpsFile
    {
        get => field ?? Roaming("retyped-warps.json");
        set;
    }

    /// <summary>The sidecars saved from the warp view, and what each save changed.</summary>
    public string SavedWarpsFile
    {
        get => field ?? Roaming("saved-warps.json");
        set;
    }

    /// <summary>Where the transients crateside wrote into sidecars came from.</summary>
    public string DetectedTransientsFolder
    {
        get => field ?? Local("detected-transients");
        set;
    }

    public string TransientOriginsFile
    {
        get => field ?? Roaming("transients.json");
        set;
    }

    /// <summary>Samples waiting for Live to analyze them afresh.</summary>
    public string LiveAnalysesFile
    {
        get => field ?? Roaming("live-analyses.json");
        set;
    }

    /// <summary>Copies of sidecars taken before crateside replaced or recycled them.</summary>
    public string WarpBackups
    {
        get => field ?? Roaming("backups", "warps");
        set;
    }

    /// <summary>Copies of tag stores taken before crateside wrote them.</summary>
    public string TagStoreBackups
    {
        get => field ?? Roaming("backups", "tag-stores");
        set;
    }

    /// <summary>Copies of files taken before a one-time startup step rewrote them.</summary>
    public string SpellingBackups
    {
        get => field ?? Roaming("backups", "spelling");
        set;
    }

    /// <summary>Where stems go when the track has a key the user would tag with.</summary>
    public string StemsKeyIdentified
    {
        get => field ?? Stems("Key Identified");
        set;
    }

    /// <summary>Where stems go when it does not — including when it has not been judged yet.</summary>
    public string StemsUnresolvedKey
    {
        get => field ?? Stems("Unresolved Key");
        set;
    }

    /// <summary>Where warp guides are kept once their track is filed: outside every folder Ableton browses (ADR 0046).</summary>
    public string KeptWarpGuides
    {
        get => field ?? Stems("Drums");
        set;
    }

    /// <summary>The file the genres were kept in, read once by the import (ADR 0082).</summary>
    public string GenresFile
    {
        get => field ?? Roaming("genres.json");
        set;
    }

    /// <summary>The names StemForge has resolved.</summary>
    public string ResolvedNamesFile
    {
        get => field ?? Roaming("names.json");
        set;
    }

    /// <summary>What <c>stemforge-cli art-track</c> found, by video.</summary>
    public string ArtTracksFile
    {
        get => field ?? Roaming("art-tracks.json");
        set;
    }

    /// <summary>Everything the user did to a track.</summary>
    public string ActionsFile
    {
        get => field ?? Roaming("actions.jsonl");
        set;
    }

    /// <summary>Every sample crateside recycled on its own initiative.</summary>
    public string DeletionsFile
    {
        get => field ?? Roaming("deletions.jsonl");
        set;
    }

    /// <summary>The record of the work crateside has run.</summary>
    public string JobsFile
    {
        get => field ?? Roaming("jobs.jsonl");
        set;
    }

    /// <summary>What a pass with no job record did to a song.</summary>
    public string StageNotesFile
    {
        get => field ?? Roaming("stage-notes.jsonl");
        set;
    }

    /// <summary>Whether the user paused separation or judging.</summary>
    /// <summary>The tracks being brought up to Premium, and the uploads found to have none (ADR 0128).</summary>
    public string PremiumUpgradesFile
    {
        get => field ?? Roaming("premium-upgrades.json");
        set;
    }

    /// <summary>Where a track's new source and new stems wait until they replace the old ones.</summary>
    public string PremiumUpgradesFolder
    {
        get => field ?? Local("premium-upgrades");
        set;
    }

    public string PremiumFile
    {
        get => field ?? Roaming("premium.json");
        set;
    }

    public string PausedFile
    {
        get => field ?? Roaming("paused.json");
        set;
    }

    /// <summary>Every source on disk, found by video ID or song.</summary>
    public string SourceIndexFile
    {
        get => field ?? Local("source-index.json");
        set;
    }

    /// <summary>How long downloads are kept.</summary>
    public string SourceRetentionFile
    {
        get => field ?? Roaming("source-retention.json");
        set;
    }

    /// <summary>The judging choices made in Settings.</summary>
    public string JudgeSettingsFile
    {
        get => field ?? Roaming("judge-settings.json");
        set;
    }

    /// <summary>Where each track's downloaded source and evidence are kept while it is worked on.</summary>
    public string WorkingFolder
    {
        get => field ?? Local("working");
        set;
    }

    /// <summary>Where each judge session runs and writes its verdict, one folder per track, named without a tilde (ADR 0084).</summary>
    public string JudgingFolder
    {
        get => field ?? Local("judging");
        set;
    }

    /// <summary>The audio of tracks that are not on YouTube, one folder per track key; never pruned (ADR 0077).</summary>
    public string ImportsFolder
    {
        get => field ?? Local("imports");
        set;
    }

    /// <summary>The cover art taken from imported files and sites, one file per track key.</summary>
    public string CoversFolder
    {
        get => field ?? Local("covers");
        set;
    }

    /// <summary>The cover pictures taken from the audio files, in two sizes per track (#159).</summary>
    public string ArtFolder
    {
        get => field ?? Local("art");
        set;
    }

    /// <summary>The folder crateside consumes: audio files and zips saved here become tracks (ADR 0077).</summary>
    public string Inbox
    {
        get =>
            field is { Length: > 0 } chosen ? chosen
            : DataRoot is { Length: > 0 } root ? Path.Combine(root, "Inbox")
            : Environment.SpecialFolder.MyMusic.GetFolderPath("crateside inbox");
        set;
    } = string.Empty;

    /// <summary>The folders the user changed in Settings.</summary>
    public string PathOverridesFile
    {
        get => field ?? Roaming("paths.json");
        set;
    }

    /// <summary>The recipe a new track is taken in with, chosen in Settings.</summary>
    public string RecipeFile
    {
        get => field ?? Roaming("recipe.json");
        set;
    }

    /// <summary>The file the intake was kept in, read once by the import (ADR 0083).</summary>
    public string IntakeFile
    {
        get => field ?? Roaming("intake.json");
        set;
    }

    /// <summary>Where the ffmpeg builds crateside fetches are kept (#163).</summary>
    public string ToolsFolder
    {
        get => field ?? Local("tools");
        set;
    }

    /// <summary>The encrypted playlist credential.</summary>
    public string TokensFolder
    {
        get => field ?? Roaming("tokens");
        set;
    }

    /// <summary>The data protection key ring.</summary>
    public string KeyRingFolder
    {
        get => field ?? Local("keys");
        set;
    }

    /// <summary>The spend-down chosen in Settings.</summary>
    public string SpendDownFile
    {
        get => field ?? Roaming("spend-down.json");
        set;
    }

    /// <summary>Which Live Collection each meaning is written to, chosen in Settings.</summary>
    public string CollectionSettingsFile
    {
        get => field ?? Roaming("collection-settings.json");
        set;
    }

    /// <summary>Written once the one-time repair of warp records lost to renames has run (ADR 0122).</summary>
    public string RenameRecordRepairFile
    {
        get => field ?? Roaming("rename-record-repair.done");
        set;
    }

    /// <summary>The auto-warp setting chosen in Settings.</summary>
    public string WarpSettingsFile
    {
        get => field ?? Roaming("warp-settings.json");
        set;
    }

    /// <summary>How many bands the Tempo tags cut an octave into, chosen in Settings.</summary>
    public string TempoTagSettingsFile
    {
        get => field ?? Roaming("tempo-tag-settings.json");
        set;
    }

    /// <summary>The file the playlist settings and track instructions were kept in, read once by the import (ADR 0083).</summary>
    public string QueueFile
    {
        get => field ?? Roaming("queue.json");
        set;
    }

    /// <summary>Where Claude Code keeps its login, which the quota is read with.</summary>
    public string ClaudeCredentialsFile
    {
        get =>
            field
            ?? (
                DataRoot is { Length: > 0 } root
                    ? Path.Combine(root, "state", "claude-credentials.json")
                    : Environment.SpecialFolder.UserProfile.GetFolderPath(
                        ".claude",
                        ".credentials.json"
                    )
            );
        set;
    }

    /// <summary>
    /// The usage reading crateside and Claude Code's hooks share (#252). Under a set data root it
    /// stays there, so an isolated run never touches the real one.
    /// </summary>
    public string ClaudeUsageFile
    {
        get =>
            field
            ?? (
                DataRoot is { Length: > 0 } root
                    ? Path.Combine(root, "state", "claude-usage.json")
                    : Environment.SpecialFolder.UserProfile.GetFolderPath(
                        ".claude",
                        "usage",
                        "state.json"
                    )
            );
        set;
    }

    /// <summary>
    /// The folder a <see cref="StemDestination"/> names. Both already exist on this machine;
    /// crateside picks between them and never invents a sibling.
    /// </summary>
    public string DestinationFor(StemDestination destination) =>
        destination switch
        {
            StemDestination.KeyIdentified => StemsKeyIdentified,
            StemDestination.UnresolvedKey => StemsUnresolvedKey,
            _ => throw new ArgumentOutOfRangeException(nameof(destination)),
        };

    private string Roaming(params ReadOnlySpan<string> parts) =>
        Under(Environment.SpecialFolder.ApplicationData, parts);

    private string Local(params ReadOnlySpan<string> parts) =>
        Under(Environment.SpecialFolder.LocalApplicationData, parts);

    private string Under(Environment.SpecialFolder folder, ReadOnlySpan<string> parts) =>
        DataRoot is { Length: > 0 } root
            ? Path.Combine([root, "state", .. parts])
            : folder.GetFolderPath(["crateside", .. parts]);

    private string Stems(string name) =>
        DataRoot is { Length: > 0 } root
            ? Path.Combine(root, "Stems", name)
            : Path.Combine(MusicStems, name);

    private string Rooted(string name) =>
        DataRoot is { Length: > 0 } root ? Path.Combine(root, name) : string.Empty;
}
