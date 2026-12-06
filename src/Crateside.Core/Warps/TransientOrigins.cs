using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using AbleKit.Analysis;

namespace Crateside.Core.Warps;

/// <summary>
/// Every transient list crateside wrote into a sidecar, by fingerprint, so it is never taken for
/// Live's, even after Live saves over the warp or the file is moved or renamed (ADR 0047).
/// </summary>
public sealed class TransientOrigins
{
    private readonly Lock _lock = new();
    private readonly string? _path;
    private readonly Dictionary<string, List<TransientOrigin>> _entries;

    public TransientOrigins(CratesidePaths paths)
        : this(paths.TransientOriginsFile) { }

    /// <summary>Keeps nothing on disk when <paramref name="path"/> is null.</summary>
    internal TransientOrigins(string? path = null)
    {
        _path = path;
        _entries = Load(path);
    }

    /// <summary>Where crateside got these transients, or null if it never wrote them: Live's own.</summary>
    /// <param name="audioPath">The sample whose sidecar holds them; a copy of Live's counts only on the file it was written to.</param>
    public TransientOrigin? Of(IReadOnlyList<Transient> transients, string audioPath)
    {
        if (transients is [])
            return null;

        var name = Path.GetFileName(audioPath);

        lock (_lock)
        {
            return _entries.TryGetValue(Fingerprint(transients), out var origins)
                ? origins.FirstOrDefault(origin =>
                    origin.Detector is not null
                    || string.Equals(origin.Audio, name, StringComparison.OrdinalIgnoreCase)
                )
                : null;
        }
    }

    public void RecordDetected(
        IReadOnlyList<Transient> transients,
        string audioPath,
        string detector
    ) => Record(transients, new TransientOrigin(Path.GetFileName(audioPath), detector, null));

    public void RecordCopied(IReadOnlyList<Transient> transients, string audioPath, string from) =>
        Record(
            transients,
            new TransientOrigin(Path.GetFileName(audioPath), null, Path.GetFileName(from))
        );

    /// <summary>
    /// Gives each origin written beside the old name the new name too, so a copy of Live's list is
    /// still known as crateside's on the renamed file.
    /// </summary>
    public void Moved(string from, string to)
    {
        var was = Path.GetFileName(from);
        var now = Path.GetFileName(to);

        lock (_lock)
        {
            var changed = false;

            foreach (var list in _entries.Values)
            {
                foreach (
                    var origin in list.Where(origin =>
                            string.Equals(origin.Audio, was, StringComparison.OrdinalIgnoreCase)
                        )
                        .ToList()
                )
                {
                    var renamed = origin with { Audio = now };

                    if (!list.Contains(renamed))
                    {
                        list.Add(renamed);
                        changed = true;
                    }
                }
            }

            if (changed && _path is not null)
                TransientOriginsJsonContext.Default.DictionaryStringListTransientOrigin.WriteFile(
                    _path,
                    _entries
                );
        }
    }

    private void Record(IReadOnlyList<Transient> transients, TransientOrigin origin)
    {
        if (transients is [])
            return;

        lock (_lock)
        {
            var fingerprint = Fingerprint(transients);

            if (!_entries.TryGetValue(fingerprint, out var origins))
                _entries[fingerprint] = origins = [];

            if (origins.Contains(origin))
                return;

            origins.Add(origin);

            if (_path is not null)
                TransientOriginsJsonContext.Default.DictionaryStringListTransientOrigin.WriteFile(
                    _path,
                    _entries
                );
        }
    }

    /// <summary>A hash of the positions alone, which Live keeps as written when it saves over a warp.</summary>
    private static string Fingerprint(IReadOnlyList<Transient> transients)
    {
        var bytes = new byte[transients.Count * sizeof(int)];

        for (var i = 0; i < transients.Count; i++)
            BinaryPrimitives.WriteInt32LittleEndian(
                bytes.AsSpan(i * sizeof(int)),
                transients[i].Position
            );

        return Convert.ToHexString(SHA256.HashData(bytes), 0, 16);
    }

    private static Dictionary<string, List<TransientOrigin>> Load(string? path) =>
        path is not null
        && TransientOriginsJsonContext.Default.DictionaryStringListTransientOrigin.ReadFileOrDefault(
            path
        )
            is { } entries
            ? entries
            : [];
}

/// <summary>Where the transients in a sidecar crateside wrote came from: its own detector, or a copy of Live's.</summary>
/// <param name="Audio">The file it was written beside, by name.</param>
/// <param name="Detector">crateside's detector and its version, such as <c>onsets 1</c>; null for a copy of Live's.</param>
/// <param name="CopiedFrom">The file whose Live-detected transients were copied, by name; null when detected.</param>
public sealed record TransientOrigin(string Audio, string? Detector, string? CopiedFrom);

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase
)]
[JsonSerializable(typeof(Dictionary<string, List<TransientOrigin>>))]
internal sealed partial class TransientOriginsJsonContext : JsonSerializerContext { }
