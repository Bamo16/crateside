using Crateside.Core.Playback;

namespace Crateside.Core.Merging;

/// <summary>The two files the merge review plays on the player, kept for one track at a time and gone when the review closes.</summary>
public sealed class MergePreviews(CratesidePaths paths)
{
    public const string MergeId = "merge-preview.flac";
    public const string AddsId = "merge-what-the-source-adds.flac";

    private readonly Lock _lock = new();
    private string? _trackKey;

    /// <summary>Raised when a track's previews appear or go, on whatever thread did it.</summary>
    public event Action? Changed;

    /// <summary>The previews of this track that are on disk, as the player lists them.</summary>
    public IReadOnlyList<PlayableFile> Of(string trackKey)
    {
        lock (_lock)
        {
            if (_trackKey != trackKey)
                return [];
        }

        return
        [
            .. new[] { (MergeId, "Merge (preview)"), (AddsId, "What the source adds") }
                .Select(file => (file.Item1, file.Item2, Path: PathOf(trackKey, file.Item1)))
                .Where(file => File.Exists(file.Path))
                .Select(file => new PlayableFile(
                    file.Item1,
                    file.Item2,
                    file.Path,
                    Status: "merge review"
                )),
        ];
    }

    /// <summary>Where a preview of the track is written; claiming it clears any other track's.</summary>
    public string Claim(string trackKey, string id)
    {
        lock (_lock)
        {
            if (_trackKey is { } other && other != trackKey)
                Delete(other);

            _trackKey = trackKey;
        }

        Directory.CreateDirectory(FolderOf(trackKey));

        return PathOf(trackKey, id);
    }

    public void Announce() => Changed?.Invoke();

    public void Clear(string trackKey)
    {
        lock (_lock)
        {
            if (_trackKey != trackKey)
                return;

            Delete(trackKey);
            _trackKey = null;
        }

        Changed?.Invoke();
    }

    private void Delete(string trackKey)
    {
        try
        {
            if (Directory.Exists(FolderOf(trackKey)))
                Directory.Delete(FolderOf(trackKey), recursive: true);
        }
        // A preview the player still holds open is cleared with the next one.
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private string FolderOf(string trackKey) => Path.Combine(paths.MergePreviewsFolder, trackKey);

    private string PathOf(string trackKey, string id) => Path.Combine(FolderOf(trackKey), id);
}
