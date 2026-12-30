using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Samples;
using Crateside.Core.SourceOffsets;
using TagLib.Ogg;
using File = System.IO.File;

namespace Crateside.Core.Orchestration.Download;

/// <summary>One file to be replaced where it is; <paramref name="Preset"/> is null for a kept source.</summary>
public sealed record Replacement(string Path, string? Preset);

/// <summary>
/// Puts new audio where old audio is, keeping the path, the tags and the sidecar, the old file going
/// to the Recycle Bin (ADR 0128). The new and a copy of the old stand beside each file until all of
/// them are in, so a stop at any point is finished by running it again and a failure is undone.
/// </summary>
public static class StemReplacement
{
    private const string Incoming = ".premium-new.tmp";

    private const string Outgoing = ".premium-old.tmp";

    // The new one's name from just before the old goes until it lands, so a file that is not there
    // without it was moved or deleted by someone else.
    private const string Landing = ".premium-now.tmp";

    private const string Partial = ".premium-part.tmp";

    /// <summary>Whether the file already holds the new audio.</summary>
    public static bool IsDone(string path) =>
        StemTagReader.Read(path)?.Provenance?.IsPremium is true;

    /// <summary>The sample count and rate, or null when the file cannot be read.</summary>
    public static (long Frames, int Rate)? Shape(string path)
    {
        try
        {
            using var file = TagLib.File.Create(path);
            var rate = file.Properties.AudioSampleRate;

            return rate > 0
                ? ((long)Math.Round(file.Properties.Duration.TotalSeconds * rate), rate)
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Whether something holds the file, as Live does, so that it cannot be replaced.</summary>
    public static bool IsHeld(string path)
    {
        if (!File.Exists(path))
            return false;

        try
        {
            using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    /// Replaces every file with the audio <paramref name="audioFor"/> names, all of them or none;
    /// answers why not, leaving every old file in place.
    /// </summary>
    /// <param name="put">Hears each path whose file was just put there, old or new.</param>
    public static string? Apply(
        IReadOnlyList<Replacement> replacements,
        Func<Replacement, string> audioFor,
        string scratch,
        DeletionLog deletions,
        Action<string>? put = null
    )
    {
        var pending = replacements.Where(one => !IsDone(one.Path)).ToArray();

        // The old file's only other copy is the one in the bin, so none goes where it would be lost.
        foreach (var one in pending)
            if (deletions.CannotRecycle(one.Path) is { } why)
                return $"{Path.GetFileName(one.Path)} cannot be recycled: {why}";

        try
        {
            // Everything is made ready before the first old file goes.
            var ready = pending
                .Select(one => (one.Path, Was: Prepare(one.Path, audioFor(one), scratch)))
                .ToArray();

            if (pending.FirstOrDefault(one => IsHeld(one.Path)) is { } held)
            {
                Restore(replacements, put);

                return $"{Path.GetFileName(held.Path)} is open";
            }

            foreach (var (path, was) in ready)
            {
                if (was is not null)
                {
                    if (!was.Holds)
                        throw new IOException(
                            $"{Path.GetFileName(path)} was moved or changed meanwhile"
                        );

                    File.Move(path + Incoming, path + Landing);
                    deletions.Recycle(path, "replaced by Premium audio");
                }

                File.Move(path + Landing, path);

                if (File.Exists(path + Outgoing))
                    File.SetAttributes(path, File.GetAttributes(path + Outgoing));

                put?.Invoke(path);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Restore(replacements, put);

            return ex.Message;
        }

        foreach (var one in replacements)
            Tidy(one.Path);

        return null;
    }

    /// <summary>Puts the old files back over whatever a stopped run had replaced.</summary>
    public static void Restore(IReadOnlyList<Replacement> replacements, Action<string>? put = null)
    {
        foreach (var one in replacements)
        {
            var old = one.Path + Outgoing;

            try
            {
                if (
                    File.Exists(old)
                    && (File.Exists(one.Path) ? IsDone(one.Path) : File.Exists(one.Path + Landing))
                )
                {
                    Writable(one.Path);
                    File.Move(old, one.Path, overwrite: true);
                    put?.Invoke(one.Path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Its copy stays beside it, for the next run.
                continue;
            }

            Tidy(one.Path);
        }
    }

    /// <summary>
    /// Undoes what a stop left anywhere under these folders, whether or not anything still says that a
    /// replacement was under way: the record of it can be lost, and the files beside each other are not.
    /// </summary>
    public static void RestoreAll(IEnumerable<string?> folders, Action<string>? put = null) =>
        Restore(
            [
                .. folders
                    .Where(Directory.Exists)
                    .SelectMany(folder =>
                        Directory.EnumerateFiles(
                            folder!,
                            $"*{Outgoing}",
                            new EnumerationOptions
                            {
                                RecurseSubdirectories = true,
                                IgnoreInaccessible = true,
                            }
                        )
                    )
                    .Select(old => new Replacement(old[..^Outgoing.Length], null)),
            ],
            put
        );

    private static void Tidy(string path)
    {
        foreach (var beside in (string[])[Incoming, Landing, Outgoing, Partial])
        {
            try
            {
                Writable(path + beside);
                File.Delete(path + beside);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static void Writable(string path)
    {
        if (File.Exists(path))
            File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
    }

    /// <summary>
    /// Stands the new audio, carrying the old file's tags, and a copy of the old beside the file, and
    /// answers the old file as it was; null where a stop left only the new one, already tagged.
    /// </summary>
    private static FileStamp? Prepare(string path, string audio, string scratch)
    {
        if (FileStamp.Of(path) is not { } was)
            return File.Exists(path + Landing)
                ? null
                : throw new IOException($"{Path.GetFileName(path)} is missing");

        Copy(path, path + Outgoing, path + Partial);

        Directory.CreateDirectory(scratch);
        var tagged = Path.Combine(scratch, $"tagged{Path.GetExtension(path)}");
        File.Copy(audio, tagged, overwrite: true);
        CopyTags(path, tagged);
        // The library orders files by when they arrived, and this one has been there all along.
        File.SetCreationTimeUtc(tagged, File.GetCreationTimeUtc(path));
        Copy(tagged, path + Incoming, path + Partial);
        File.Delete(tagged);

        return was;
    }

    /// <summary>A copy that exists only once it is whole, and on the disk rather than in its cache.</summary>
    private static void Copy(string from, string to, string partial)
    {
        Writable(partial);
        File.Copy(from, partial, overwrite: true);
        var attributes = File.GetAttributes(partial);
        Writable(partial);

        using (var copy = new FileStream(partial, FileMode.Open, FileAccess.ReadWrite))
            copy.Flush(flushToDisk: true);

        File.SetCreationTimeUtc(partial, File.GetCreationTimeUtc(from));
        File.SetAttributes(partial, attributes);
        Writable(to);
        File.Move(partial, to, overwrite: true);
    }

    /// <summary>The old file's tags on the new audio, all but the comment, which says what the new one was cut from.</summary>
    private static void CopyTags(string from, string onto)
    {
        try
        {
            using var old = TagLib.File.Create(from);
            using var made = TagLib.File.Create(onto);

            if (
                old.GetTag(TagLib.TagTypes.Xiph) is XiphComment before
                && made.GetTag(TagLib.TagTypes.Xiph, true) is XiphComment after
            )
            {
                foreach (var field in after.ToList().Where(field => !IsProvenance(field)))
                    after.RemoveField(field);

                foreach (var field in before.ToList().Where(field => !IsProvenance(field)))
                    after.SetField(field, before.GetField(field));

                made.Tag.Pictures = old.Tag.Pictures;
            }
            else
            {
                var comment = made.Tag.Comment;
                old.Tag.CopyTo(made.Tag, true);
                made.Tag.Comment = comment;
            }

            // What the user said a file never cut is stays with it (ADR 0028).
            if (
                StemProvenance.Parse(old.Tag.Comment)?.Type is { } type
                && StemProvenance.Parse(made.Tag.Comment) is { Type: null }
            )
                made.Tag.Comment = $"{made.Tag.Comment} | {StemProvenance.TypePrefix}{type}";

            made.Save();
        }
        catch (Exception ex)
            when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
        {
            throw new IOException(
                $"the tags of {Path.GetFileName(from)} could not be carried over: {ex.Message}"
            );
        }
    }

    private static bool IsProvenance(string field) =>
        field.Equals("COMMENT", StringComparison.OrdinalIgnoreCase)
        || field.Equals("DESCRIPTION", StringComparison.OrdinalIgnoreCase);
}
